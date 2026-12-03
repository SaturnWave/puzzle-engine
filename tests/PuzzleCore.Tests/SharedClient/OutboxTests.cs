using System;
using PuzzleCore.Json;
using PuzzleCore.Records;
using SharedClient;
using SharedClient.Analytics;
using Xunit;

namespace PuzzleCore.Tests.SharedClient
{
    /// <summary>
    /// The shared client package's outbox (Q91, P12 item 8): one batch per game session, written whole under its own key,
    /// oldest first, leaving only once its session has ended and a write of all of it is confirmed; never more than a
    /// day's cap of writes; and bounded, an item beyond the bound dropped and counted.
    /// </summary>
    public sealed class OutboxTests
    {
        private const long Start = 1_796_000_000;
        private static readonly DailyWriteCap Twenty = new DailyWriteCap(20);

        [Fact]
        public void An_empty_outbox_has_nothing_to_write()
        {
            Assert.Empty(Outbox.Empty.Batches);
            Assert.Equal(0, Outbox.Empty.ContentBytes);
            Assert.Equal(DayWriteCount.None, Outbox.Empty.Writes);
            Assert.False(Outbox.Empty.NextWrite(At(0), Twenty).HasValue);
        }

        [Fact]
        public void A_sessions_batch_is_written_whole_under_its_key()
        {
            Outbox outbox = Outbox.Empty.Opened(Session(3), Header(), At(0)).WithEvent(AnalyticsEvents.SessionStart(At(0))).WithRecord("""{"r":1}""");

            PendingWrite write = Next(outbox, At(10));

            Assert.Equal("K7Q2MU-3-1796000000", write.Key);
            Assert.Equal(Session(3), write.Session);
            Assert.Equal(At(0), write.OpenedAt);
            Assert.Equal(
                """{"build":"0.12.0-da93f55","consent_given_at_s":1795990000,"dropped":0,"events":[{"client_time_s":1796000000,"event":"session_start"}],"format":"puzzle-play-data","format_version":1,"game":"jam","notice":"greybox-1","opened_at_s":1796000000,"records":["{\"r\":1}"],"session":3,"session_ended":false,"tester":"K7Q2MU"}""",
                write.Body);
        }

        [Fact]
        public void A_written_batch_stays_until_its_session_ends_and_that_is_written_too()
        {
            Outbox outbox = Outbox.Empty.Opened(Session(1), Header(), At(0)).WithEvent(AnalyticsEvents.SessionStart(At(0)));
            Outbox written = outbox.Reported(Next(outbox, At(1)), SinkResult.Done, At(2));

            Assert.False(written.NextWrite(At(3), Twenty).HasValue);
            Assert.Single(written.Batches);
            Assert.Equal(1, written.Batches[0].ChangesWritten);

            Outbox ended = written.Closed();
            PendingWrite last = Next(ended, At(4));
            Outbox done = ended.Reported(last, SinkResult.Done, At(5));

            Assert.Contains("\"session_ended\":true", last.Body, StringComparison.Ordinal);
            Assert.Empty(done.Batches);
            Assert.False(done.NextWrite(At(6), Twenty).HasValue);
        }

        [Fact]
        public void A_write_confirmed_after_more_arrived_covers_only_what_it_held()
        {
            Outbox outbox = Outbox.Empty.Opened(Session(1), Header(), At(0)).WithEvent(AnalyticsEvents.SessionStart(At(0)));
            PendingWrite early = Next(outbox, At(1));

            Outbox reported = outbox.WithEvent(AnalyticsEvents.Stall(At(30))).Closed().Reported(early, SinkResult.Done, At(31));

            Assert.Single(reported.Batches);
            Assert.True(reported.Batches[0].IsWritePending);
            Assert.Equal(1, reported.Batches[0].ChangesWritten);
            Assert.Equal(3, reported.Batches[0].Changes);
            Assert.Contains("\"event\":\"stall\"", Next(reported, At(32)).Body, StringComparison.Ordinal);
        }

        [Fact]
        public void A_late_report_of_an_older_write_never_takes_back_a_newer_one()
        {
            Outbox outbox = Outbox.Empty.Opened(Session(1), Header(), At(0)).WithEvent(AnalyticsEvents.SessionStart(At(0)));
            PendingWrite older = Next(outbox, At(1));
            Outbox more = outbox.WithEvent(AnalyticsEvents.Stall(At(30)));
            PendingWrite newer = Next(more, At(31));

            Outbox reported = more.Reported(newer, SinkResult.Done, At(32)).Reported(older, SinkResult.Done, At(33));

            Assert.Equal(2, reported.Batches[0].ChangesWritten);
            Assert.False(reported.NextWrite(At(34), Twenty).HasValue);
        }

        [Theory]
        [InlineData(SinkResult.Refused)]
        [InlineData(SinkResult.Unreachable)]
        public void A_write_that_failed_keeps_the_batch_and_counts_toward_the_day(SinkResult result)
        {
            Outbox outbox = Outbox.Empty.Opened(Session(1), Header(), At(0)).WithEvent(AnalyticsEvents.SessionStart(At(0))).Closed();

            Outbox after = outbox.Reported(Next(outbox, At(1)), result, At(2));

            Assert.Single(after.Batches);
            Assert.Equal(0, after.Batches[0].ChangesWritten);
            Assert.True(after.Batches[0].IsWritePending);
            Assert.Equal(new DayWriteCount(At(2).Day, 1), after.Writes);
        }

        [Fact]
        public void The_daily_cap_holds_writes_back_until_the_next_utc_day()
        {
            Outbox outbox = Outbox.Empty.Opened(Session(1), Header(), At(0)).WithEvent(AnalyticsEvents.SessionStart(At(0)));
            var two = new DailyWriteCap(2);
            Outbox once = outbox.Reported(Next(outbox, At(1)), SinkResult.Unreachable, At(1));
            Outbox twice = once.Reported(Next(once, At(2)), SinkResult.Unreachable, At(2));
            UtcInstant nextDay = new UtcInstant(checked((At(0).Day.Number + 1) * 86_400));
            UtcInstant dayBefore = new UtcInstant(checked((At(0).Day.Number * 86_400) - 1));

            Assert.True(once.NextWrite(At(3), two).HasValue);
            Assert.False(twice.NextWrite(At(3), two).HasValue);
            Assert.True(twice.NextWrite(nextDay, two).HasValue);
            Assert.True(twice.NextWrite(dayBefore, two).HasValue);
            Assert.Equal(new DayWriteCount(At(0).Day, 2), twice.Writes);
            Assert.Equal(new DayWriteCount(nextDay.Day, 1), twice.Reported(Next(twice, nextDay), SinkResult.Done, nextDay).Writes);
        }

        [Fact]
        public void The_oldest_pending_batch_goes_first_and_a_new_session_ends_the_one_before()
        {
            Outbox outbox = Outbox.Empty
                .Opened(Session(1), Header(), At(0)).WithEvent(AnalyticsEvents.SessionStart(At(0)))
                .Opened(Session(4), Header(), At(5_000)).WithEvent(AnalyticsEvents.SessionStart(At(5_000)));

            Assert.Equal(BatchState.Closed, outbox.Batches[0].State);
            Assert.Equal(BatchState.Open, outbox.Batches[1].State);
            PendingWrite first = Next(outbox, At(5_001));
            Assert.Equal("K7Q2MU-1-1796000000", first.Key);

            Outbox rest = outbox.Reported(first, SinkResult.Done, At(5_002));

            Assert.Single(rest.Batches);
            Assert.Equal("K7Q2MU-4-1796005000", Next(rest, At(5_003)).Key);
        }

        [Fact]
        public void A_relaunch_inside_a_session_goes_on_with_its_batch_and_sessions_never_go_back()
        {
            Outbox outbox = Outbox.Empty.Opened(Session(2), Header(), At(0));
            var later = new EnvelopeHeader(GameKind.Jam, Parsed(BuildName.Parse("0.12.1")), Parsed(TesterId.Parse("K7Q2MU")), Parsed(NoticeVersion.Parse("greybox-1")), At(-10_000));

            Assert.Same(outbox, outbox.Opened(Session(2), later, At(600)));
            Assert.Throws<ArgumentException>(() => outbox.Opened(Session(1), Header(), At(700)));
            Assert.Throws<ArgumentException>(() => outbox.Closed().Opened(Session(2), Header(), At(800)));
            Assert.Throws<ArgumentException>(() => Outbox.Empty.Opened(default, Header(), At(0)));
        }

        [Fact]
        public void Items_go_only_into_an_open_batch()
        {
            Assert.Throws<InvalidOperationException>(() => Outbox.Empty.WithEvent(AnalyticsEvents.Stall(At(0))));
            Assert.Throws<InvalidOperationException>(() => Outbox.Empty.Opened(Session(1), Header(), At(0)).Closed().WithRecord("{}"));
            Assert.Same(Outbox.Empty, Outbox.Empty.Closed());
        }

        [Fact]
        public void A_full_outbox_drops_what_does_not_fit_and_counts_it()
        {
            AnalyticsEvent start = AnalyticsEvents.SessionStart(At(0));
            int eventBytes = JsonWriter.Canonical(start.Json).Length;
            string almostAll = new string('x', Outbox.MaxContentBytes - eventBytes + 1 - 2);
            Outbox full = Outbox.Empty.Opened(Session(1), Header(), At(0)).WithRecord(almostAll);

            Outbox dropped = full.WithEvent(start);
            Outbox kept = full.WithRecord(new string('y', eventBytes - 1 - 2));

            Assert.Equal(Outbox.MaxContentBytes - eventBytes + 1, full.ContentBytes);
            Assert.Equal(1, dropped.Batches[0].Dropped);
            Assert.Empty(dropped.Batches[0].Events);
            Assert.Equal(full.ContentBytes, dropped.ContentBytes);
            Assert.Equal(full.Batches[0].Changes + 1, dropped.Batches[0].Changes);
            Assert.Contains("\"dropped\":1", Next(dropped, At(1)).Body, StringComparison.Ordinal);
            Assert.Equal(Outbox.MaxContentBytes, kept.ContentBytes);
            Assert.Equal(2, kept.Batches[0].Records.Count);
        }

        [Fact]
        public void An_items_size_is_its_utf8_bytes_as_it_stands_in_the_envelope()
        {
            Outbox outbox = Outbox.Empty.Opened(Session(1), Header(), At(0));

            Assert.Equal(4, outbox.WithRecord("é").ContentBytes);
            Assert.Equal(4, outbox.WithRecord("\"").ContentBytes);
            Assert.Equal(8, outbox.WithRecord("\n").ContentBytes);
            Assert.Equal(2, outbox.WithRecord(string.Empty).ContentBytes);
        }

        [Fact]
        public void A_report_for_a_batch_already_gone_only_counts_the_write()
        {
            Outbox outbox = Outbox.Empty.Opened(Session(1), Header(), At(0)).WithEvent(AnalyticsEvents.SessionStart(At(0))).Closed();
            PendingWrite write = Next(outbox, At(1));
            Outbox gone = outbox.Reported(write, SinkResult.Done, At(2));

            Outbox again = gone.Reported(write, SinkResult.Done, At(3));

            Assert.Empty(again.Batches);
            Assert.Equal(new DayWriteCount(At(3).Day, 2), again.Writes);
        }

        [Fact]
        public void A_cap_allows_at_least_one_write()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new DailyWriteCap(0));
            Assert.Throws<ArgumentException>(() => Outbox.Empty.NextWrite(At(0), default));
            Assert.Throws<ArgumentOutOfRangeException>(() => Outbox.Empty.Reported(Next(Outbox.Empty.Opened(Session(1), Header(), At(0)).Closed(), At(0)), (SinkResult)9, At(1)));
            Assert.Throws<ArgumentOutOfRangeException>(() => new DayWriteCount(new UtcDay(1), -1));
        }

        [Fact]
        public void The_headers_names_keep_to_their_characters()
        {
            Assert.Equal("0.12.0+build_7-rc", Parsed(BuildName.Parse("0.12.0+build_7-rc")).Text);
            Assert.False(BuildName.Parse(string.Empty).HasValue);
            Assert.False(BuildName.Parse("0.12 0").HasValue);
            Assert.Equal("K7Q2MU_x-1", Parsed(TesterId.Parse("K7Q2MU_x-1")).Text);
            Assert.False(TesterId.Parse("K7.Q2").HasValue);
            Assert.False(TesterId.Parse("K7Q2MÜ").HasValue);
            Assert.True(TesterId.Parse(new string('A', 64)).HasValue);
            Assert.False(TesterId.Parse(new string('A', 65)).HasValue);
            Assert.Equal("greybox-1.2_b", Parsed(NoticeVersion.Parse("greybox-1.2_b")).Text);
            Assert.False(NoticeVersion.Parse("greybox+1").HasValue);
            Assert.Throws<ArgumentException>(() => new EnvelopeHeader(GameKind.Jam, default, Parsed(TesterId.Parse("K")), Parsed(NoticeVersion.Parse("n")), At(0)));
            Assert.Throws<ArgumentException>(() => new EnvelopeHeader(GameKind.Jam, Parsed(BuildName.Parse("b")), default, Parsed(NoticeVersion.Parse("n")), At(0)));
            Assert.Throws<ArgumentException>(() => new EnvelopeHeader(GameKind.Jam, Parsed(BuildName.Parse("b")), Parsed(TesterId.Parse("K")), default, At(0)));
            Assert.Throws<ArgumentOutOfRangeException>(() => new EnvelopeHeader((GameKind)9, Parsed(BuildName.Parse("b")), Parsed(TesterId.Parse("K")), Parsed(NoticeVersion.Parse("n")), At(0)));
            Assert.Equal(Header(), Header());
        }

        internal static EnvelopeHeader Header() =>
            new EnvelopeHeader(GameKind.Jam, Parsed(BuildName.Parse("0.12.0-da93f55")), Parsed(TesterId.Parse("K7Q2MU")), Parsed(NoticeVersion.Parse("greybox-1")), At(-10_000));

        internal static UtcInstant At(long seconds) => new UtcInstant(checked(Start + seconds));

        internal static GameSessionNumber Session(int number) => new GameSessionNumber(number);

        internal static PendingWrite Next(Outbox outbox, UtcInstant now) =>
            outbox.NextWrite(now, Twenty).TryGet(out PendingWrite? write) ? write : throw new InvalidOperationException("Nothing to write.");

        internal static T Parsed<T>(Option<T> option) => option.TryGet(out T? value) ? value : throw new ArgumentException("Did not parse.", nameof(option));
    }
}
