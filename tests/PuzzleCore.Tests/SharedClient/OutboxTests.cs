using System;
using System.Linq;
using PuzzleCore.Json;
using PuzzleCore.Records;
using SharedClient;
using SharedClient.Analytics;
using Xunit;

namespace PuzzleCore.Tests.SharedClient
{
    /// <summary>
    /// The shared client package's outbox (Q91, P12 item 8): one batch per game session, written whole under its own key,
    /// oldest first, one write at a time, a batch leaving only once its session has ended and a write of all of it is
    /// confirmed; never more than a day's cap of writes, each counted as it starts; and bounded, an item beyond the bound
    /// dropped and counted.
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
            Assert.False(Outbox.Empty.IsWriting);
            Assert.False(Outbox.Empty.StartWrite(At(0), Twenty).HasValue);
        }

        [Fact]
        public void A_sessions_batch_is_written_whole_under_its_key_and_the_write_counts_as_it_starts()
        {
            Outbox outbox = Outbox.Empty.Opened(Session(3), Header(), At(0)).WithEvent(AnalyticsEvents.SessionStart(At(0))).WithRecord("""{"r":1}""");

            StartedWrite started = Begin(outbox, At(10));

            Assert.Equal("K7Q2MU-3-1796000000", started.Write.Key);
            Assert.Equal(Session(3), started.Write.Session);
            Assert.Equal(At(0), started.Write.OpenedAt);
            Assert.Equal(2, started.Write.Changes);
            Assert.Equal(
                """{"build":"0.12.0-da93f55","changes":2,"consent_given_at_s":1795990000,"dropped_events":0,"dropped_records":0,"events":[{"client_time_s":1796000000,"event":"session_start"}],"format":"puzzle-play-data","format_version":1,"game":"jam","notice":"greybox-1","opened_at_s":1796000000,"records":["{\"r\":1}"],"session":3,"session_ended":false,"tester":"K7Q2MU"}""",
                started.Write.Body);
            Assert.True(started.Outbox.IsWriting);
            Assert.Equal(new DayWriteCount(At(10).Day, 1), started.Outbox.Writes);
            Assert.Equal(DayWriteCount.None, outbox.Writes);
        }

        [Fact]
        public void A_written_batch_stays_open_until_the_next_session_ends_it_and_that_is_written_too()
        {
            Outbox outbox = Outbox.Empty.Opened(Session(1), Header(), At(0)).WithEvent(AnalyticsEvents.SessionStart(At(0)));
            Outbox written = Confirmed(outbox, At(1));

            Assert.False(written.StartWrite(At(2), Twenty).HasValue);
            Assert.Single(written.Batches);
            Assert.Equal(1, written.Batches[0].ChangesWritten);

            Outbox next = written.Opened(Session(2), Header(), At(5_000));
            StartedWrite last = Begin(next, At(5_001));
            Outbox done = last.Outbox.Reported(last.Write, SinkResult.Done);

            Assert.Equal("K7Q2MU-1-1796000000", last.Write.Key);
            Assert.Contains("\"session_ended\":true", last.Write.Body, StringComparison.Ordinal);
            Assert.Equal(new[] { Session(2) }, done.Batches.Select(batch => batch.Session));
            Assert.False(done.StartWrite(At(5_002), Twenty).HasValue);
        }

        [Fact]
        public void One_write_at_a_time()
        {
            Outbox outbox = Outbox.Empty.Opened(Session(1), Header(), At(0)).WithEvent(AnalyticsEvents.SessionStart(At(0)));
            StartedWrite started = Begin(outbox, At(1));
            Outbox more = started.Outbox.WithEvent(AnalyticsEvents.Stall(At(30))).Opened(Session(2), Header(), At(4_000)).WithEvent(AnalyticsEvents.SessionStart(At(4_000)));

            Assert.True(more.IsWriting);
            Assert.False(more.StartWrite(At(4_001), Twenty).HasValue);
            Outbox reported = more.Reported(started.Write, SinkResult.Unreachable);
            Assert.False(reported.IsWriting);
            Assert.True(reported.StartWrite(At(4_002), Twenty).HasValue);
        }

        [Fact]
        public void A_write_confirmed_after_more_arrived_covers_only_what_it_held()
        {
            Outbox outbox = Outbox.Empty.Opened(Session(1), Header(), At(0)).WithEvent(AnalyticsEvents.SessionStart(At(0)));
            StartedWrite early = Begin(outbox, At(1));

            Outbox reported = early.Outbox
                .WithEvent(AnalyticsEvents.Stall(At(30)))
                .Opened(Session(2), Header(), At(4_000))
                .Reported(early.Write, SinkResult.Done);

            Assert.Equal(2, reported.Batches.Count);
            Assert.True(reported.Batches[0].IsWritePending);
            Assert.Equal(1, reported.Batches[0].ChangesWritten);
            Assert.Equal(3, reported.Batches[0].Changes);
            Assert.Contains("\"event\":\"stall\"", Begin(reported, At(4_001)).Write.Body, StringComparison.Ordinal);
        }

        [Theory]
        [InlineData(SinkResult.Refused)]
        [InlineData(SinkResult.Unreachable)]
        public void A_write_that_failed_keeps_the_batch_and_still_counted_when_it_started(SinkResult result)
        {
            Outbox outbox = Outbox.Empty.Opened(Session(1), Header(), At(0)).WithEvent(AnalyticsEvents.SessionStart(At(0)));
            StartedWrite started = Begin(outbox, At(1));

            Outbox after = started.Outbox.Reported(started.Write, result);

            Assert.Single(after.Batches);
            Assert.Equal(0, after.Batches[0].ChangesWritten);
            Assert.True(after.Batches[0].IsWritePending);
            Assert.False(after.IsWriting);
            Assert.Equal(new DayWriteCount(At(1).Day, 1), after.Writes);
        }

        [Fact]
        public void The_daily_cap_holds_writes_back_until_the_next_utc_day()
        {
            Outbox outbox = Outbox.Empty.Opened(Session(1), Header(), At(0)).WithEvent(AnalyticsEvents.SessionStart(At(0)));
            var two = new DailyWriteCap(2);
            Outbox once = Failed(outbox, At(1), two);
            Outbox twice = Failed(once, At(2), two);
            var nextDay = new UtcInstant(checked((At(0).Day.Number + 1) * 86_400));
            var dayBefore = new UtcInstant(checked((At(0).Day.Number * 86_400) - 1));

            Assert.True(once.StartWrite(At(3), two).HasValue);
            Assert.False(twice.StartWrite(At(3), two).HasValue);
            Assert.True(twice.StartWrite(nextDay, two).HasValue);
            Assert.True(twice.StartWrite(dayBefore, two).HasValue);
            Assert.Equal(new DayWriteCount(At(0).Day, 2), twice.Writes);
            Assert.Equal(new DayWriteCount(nextDay.Day, 1), Begin(twice, nextDay, two).Outbox.Writes);
        }

        [Fact]
        public void A_write_out_when_the_app_stopped_stays_counted_and_the_outbox_read_back_has_none_out()
        {
            Outbox outbox = Outbox.Empty.Opened(Session(1), Header(), At(0)).WithEvent(AnalyticsEvents.SessionStart(At(0)));
            StartedWrite started = Begin(outbox, At(1));

            Outbox relaunched = Assert.IsType<FileLoadResult<Outbox>.Loaded>(OutboxText.Read(OutboxText.Write(started.Outbox))).Value;

            Assert.False(relaunched.IsWriting);
            Assert.Equal(new DayWriteCount(At(1).Day, 1), relaunched.Writes);
            Assert.Equal(started.Write.Body, Begin(relaunched, At(2)).Write.Body);
            Assert.Same(relaunched, relaunched.Reported(started.Write, SinkResult.Done));
        }

        [Fact]
        public void The_oldest_pending_batch_goes_first_and_a_new_session_ends_the_one_before()
        {
            Outbox outbox = Outbox.Empty
                .Opened(Session(1), Header(), At(0)).WithEvent(AnalyticsEvents.SessionStart(At(0)))
                .Opened(Session(4), Header(), At(5_000)).WithEvent(AnalyticsEvents.SessionStart(At(5_000)));

            Assert.Equal(BatchState.Closed, outbox.Batches[0].State);
            Assert.Equal(BatchState.Open, outbox.Batches[1].State);
            StartedWrite first = Begin(outbox, At(5_001));
            Assert.Equal("K7Q2MU-1-1796000000", first.Write.Key);

            Outbox rest = first.Outbox.Reported(first.Write, SinkResult.Done);

            Assert.Single(rest.Batches);
            Assert.Equal("K7Q2MU-4-1796005000", Begin(rest, At(5_003)).Write.Key);
        }

        [Fact]
        public void A_relaunch_inside_a_session_goes_on_with_its_batch_and_sessions_never_go_back()
        {
            Outbox outbox = Outbox.Empty.Opened(Session(2), Header(), At(0));
            var later = new EnvelopeHeader(GameKind.Jam, Parsed(BuildName.Parse("0.12.1")), Parsed(TesterId.Parse("K7Q2MU")), Parsed(NoticeVersion.Parse("greybox-1")), At(-10_000));

            Assert.Same(outbox, outbox.Opened(Session(2), later, At(600)));
            Assert.Throws<ArgumentException>(() => outbox.Opened(Session(1), Header(), At(700)));
            Assert.Throws<ArgumentException>(() => outbox.Opened(Session(3), Header(), At(800)).Opened(Session(2), Header(), At(900)));
            Assert.Throws<ArgumentException>(() => Outbox.Empty.Opened(default, Header(), At(0)));
        }

        [Fact]
        public void An_ended_sessions_batch_read_back_as_the_newest_never_opens_again_or_takes_an_item()
        {
            string text = OutboxText.Write(Outbox.Empty.Opened(Session(2), Header(), At(0)).WithEvent(AnalyticsEvents.Stall(At(1))))
                .Replace("\"changes\":1,", "\"changes\":2,", StringComparison.Ordinal)
                .Replace("\"session_ended\":false", "\"session_ended\":true", StringComparison.Ordinal);
            Outbox ended = Assert.IsType<FileLoadResult<Outbox>.Loaded>(OutboxText.Read(text)).Value;

            Assert.Equal(BatchState.Closed, ended.Batches[0].State);
            Assert.Throws<ArgumentException>(() => ended.Opened(Session(2), Header(), At(5)));
            Assert.Throws<InvalidOperationException>(() => ended.WithRecord("{}"));
            Assert.Equal(BatchState.Open, ended.Opened(Session(3), Header(), At(6)).Batches[1].State);
        }

        [Fact]
        public void Items_go_only_into_an_open_batch()
        {
            Assert.Throws<InvalidOperationException>(() => Outbox.Empty.WithEvent(AnalyticsEvents.Stall(At(0))));
            Assert.Throws<InvalidOperationException>(() => Outbox.Empty.WithRecord("{}"));
        }

        [Fact]
        public void A_full_outbox_drops_what_does_not_fit_and_counts_events_and_records_apart()
        {
            AnalyticsEvent start = AnalyticsEvents.SessionStart(At(0));
            int eventBytes = JsonWriter.Canonical(start.Json).Length;
            string almostAll = new string('x', Outbox.MaxContentBytes - eventBytes + 1 - 2);
            Outbox full = Outbox.Empty.Opened(Session(1), Header(), At(0)).WithRecord(almostAll);

            Outbox droppedEvent = full.WithEvent(start);
            Outbox droppedRecord = full.WithRecord(new string('y', eventBytes));
            Outbox kept = full.WithRecord(new string('y', eventBytes - 1 - 2));

            Assert.Equal(Outbox.MaxContentBytes - eventBytes + 1, full.ContentBytes);
            Assert.Equal((1, 0), (droppedEvent.Batches[0].DroppedEvents, droppedEvent.Batches[0].DroppedRecords));
            Assert.Equal((0, 1), (droppedRecord.Batches[0].DroppedEvents, droppedRecord.Batches[0].DroppedRecords));
            Assert.Empty(droppedEvent.Batches[0].Events);
            Assert.Equal(full.ContentBytes, droppedEvent.ContentBytes);
            Assert.Equal(full.Batches[0].Changes + 1, droppedEvent.Batches[0].Changes);
            Assert.Equal(full.Batches[0].Changes + 1, droppedRecord.Batches[0].Changes);
            Assert.Contains("\"dropped_events\":1,\"dropped_records\":0", Begin(droppedEvent, At(1)).Write.Body, StringComparison.Ordinal);
            Assert.Contains("\"dropped_events\":0,\"dropped_records\":1", Begin(droppedRecord, At(1)).Write.Body, StringComparison.Ordinal);
            Assert.Equal(Outbox.MaxContentBytes, kept.ContentBytes);
            Assert.Equal(2, kept.Batches[0].Records.Count);
        }

        [Fact]
        public void The_bound_holds_across_every_batch()
        {
            Outbox outbox = Outbox.Empty
                .Opened(Session(1), Header(), At(0)).WithRecord(new string('x', Outbox.MaxContentBytes - 100))
                .Opened(Session(2), Header(), At(4_000));

            Outbox after = outbox.WithRecord(new string('y', 200));

            Assert.Empty(after.Batches[1].Records);
            Assert.Equal(1, after.Batches[1].DroppedRecords);
            Assert.Equal(Outbox.MaxContentBytes - 98, after.ContentBytes);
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
        public void A_report_of_a_write_that_is_not_the_one_out_changes_nothing()
        {
            Outbox outbox = Outbox.Empty.Opened(Session(1), Header(), At(0)).WithEvent(AnalyticsEvents.SessionStart(At(0)));
            StartedWrite started = Begin(outbox, At(1));
            Outbox reported = started.Outbox.Reported(started.Write, SinkResult.Done);
            Outbox discarded = Outbox.Empty.Opened(Session(1), Header(), At(0)).WithEvent(AnalyticsEvents.Stall(At(0)));

            Assert.Same(reported, reported.Reported(started.Write, SinkResult.Done));
            Assert.Same(discarded, discarded.Reported(started.Write, SinkResult.Done));
            Assert.Same(outbox, outbox.Reported(started.Write, SinkResult.Done));
        }

        [Fact]
        public void While_one_write_is_out_a_report_of_another_changes_nothing()
        {
            Outbox outbox = Outbox.Empty.Opened(Session(1), Header(), At(0)).WithEvent(AnalyticsEvents.SessionStart(At(0)));
            StartedWrite mine = Begin(outbox, At(1));
            StartedWrite other = Begin(outbox, At(1));

            Outbox after = mine.Outbox.Reported(other.Write, SinkResult.Done);

            Assert.Same(mine.Outbox, after);
            Assert.True(after.IsWriting);
            Assert.Equal(0, after.Batches[0].ChangesWritten);
        }

        [Fact]
        public void A_cap_allows_at_least_one_write_and_results_keep_to_their_set()
        {
            Outbox outbox = Outbox.Empty.Opened(Session(1), Header(), At(0)).WithEvent(AnalyticsEvents.SessionStart(At(0)));
            StartedWrite started = Begin(outbox, At(1));

            Assert.Throws<ArgumentOutOfRangeException>(() => new DailyWriteCap(0));
            Assert.Throws<ArgumentException>(() => outbox.StartWrite(At(0), default));
            Assert.Throws<ArgumentOutOfRangeException>(() => started.Outbox.Reported(started.Write, (SinkResult)9));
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

        /// <summary>The write the outbox starts at <paramref name="now"/> under a cap of twenty, or of <paramref name="cap"/>.</summary>
        internal static StartedWrite Begin(Outbox outbox, UtcInstant now, DailyWriteCap? cap = null) =>
            outbox.StartWrite(now, cap ?? Twenty).TryGet(out StartedWrite? started) ? started : throw new InvalidOperationException("Nothing to write.");

        /// <summary>The outbox after its next write, started at <paramref name="now"/>, is confirmed.</summary>
        internal static Outbox Confirmed(Outbox outbox, UtcInstant now)
        {
            StartedWrite started = Begin(outbox, now);
            return started.Outbox.Reported(started.Write, SinkResult.Done);
        }

        /// <summary>The outbox after its next write, started at <paramref name="now"/>, did not reach the destination.</summary>
        internal static Outbox Failed(Outbox outbox, UtcInstant now, DailyWriteCap cap)
        {
            StartedWrite started = Begin(outbox, now, cap);
            return started.Outbox.Reported(started.Write, SinkResult.Unreachable);
        }

        internal static T Parsed<T>(Option<T> option) => option.TryGet(out T? value) ? value : throw new ArgumentException("Did not parse.", nameof(option));
    }

}
