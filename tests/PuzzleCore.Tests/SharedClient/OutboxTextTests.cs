using System;
using System.Collections.Generic;
using System.Linq;
using PuzzleCore.Json;
using SharedClient.Analytics;
using Xunit;
using static PuzzleCore.Tests.SharedClient.OutboxTests;

namespace PuzzleCore.Tests.SharedClient
{
    /// <summary>
    /// The outbox's file (Q91, P12 item 8): canonical JSON that reads back to the same outbox, records byte for byte and
    /// events with every field they were written with; and a strict reader that names each problem's JSON path.
    /// </summary>
    public sealed class OutboxTextTests
    {
        [Fact]
        public void A_small_outbox_has_this_text()
        {
            Outbox outbox = Outbox.Empty.Opened(Session(2), Header(), At(0)).WithEvent(AnalyticsEvents.Stall(At(25)));

            Assert.Equal(
                """{"batches":[{"changes_written":0,"envelope":{"build":"0.12.0-da93f55","changes":1,"consent_given_at_s":1795990000,"dropped_events":0,"dropped_records":0,"events":[{"client_time_s":1796000025,"event":"stall"}],"format":"puzzle-play-data","format_version":1,"game":"jam","notice":"greybox-1","opened_at_s":1796000000,"records":[],"session":2,"session_ended":false,"tester":"K7Q2MU"}}],"format":"shared-client-outbox","format_version":1,"writes":{"count":0,"day":0}}""",
                OutboxText.Write(outbox));
        }

        [Fact]
        public void An_outbox_reads_back_as_it_was_written()
        {
            Outbox outbox = Sample();
            string text = OutboxText.Write(outbox);

            Outbox read = Loaded(text);

            Assert.Equal(text, OutboxText.Write(read));
            Assert.Equal(outbox.Writes, read.Writes);
            Assert.Equal(outbox.ContentBytes, read.ContentBytes);
            Assert.Equal(outbox.Batches.Select(batch => batch.Key), read.Batches.Select(batch => batch.Key));
            Assert.Equal(outbox.Batches.Select(batch => batch.ChangesWritten), read.Batches.Select(batch => batch.ChangesWritten));
            Assert.Equal(outbox.Batches.Select(batch => batch.Changes), read.Batches.Select(batch => batch.Changes));
            Assert.Equal(outbox.Batches.Select(batch => batch.State), read.Batches.Select(batch => batch.State));
            Assert.Equal(outbox.Batches.Select(batch => batch.Header), read.Batches.Select(batch => batch.Header));
            Assert.Equal(outbox.Batches.Select(batch => (batch.DroppedEvents, batch.DroppedRecords)), read.Batches.Select(batch => (batch.DroppedEvents, batch.DroppedRecords)));
            Assert.Equal(Begin(outbox, At(9_000)).Write.Body, Begin(read, At(9_000)).Write.Body);
        }

        [Fact]
        public void A_record_comes_back_byte_for_byte()
        {
            const string record = "{\"note\":\"a \\\"quote\\\", a backslash \\\\, é, 😀,\\n a tab\\t\"}\n\u0001";
            Outbox outbox = Outbox.Empty.Opened(Session(1), Header(), At(0)).WithRecord(record);

            Outbox read = Loaded(OutboxText.Write(outbox));

            Assert.Equal(record, Assert.Single(read.Batches[0].Records));
        }

        [Fact]
        public void An_event_keeps_the_fields_another_build_wrote()
        {
            string text = OutboxText.Write(Outbox.Empty.Opened(Session(1), Header(), At(0)).WithEvent(AnalyticsEvents.Stall(At(1))))
                .Replace("\"event\":\"stall\"", "\"event\":\"stall\",\"idle_ms\":21000", StringComparison.Ordinal);

            Outbox read = Loaded(text);

            Assert.Equal(text, OutboxText.Write(read));
            Assert.Contains("\"idle_ms\":21000", Begin(read, At(2)).Write.Body, StringComparison.Ordinal);
        }

        [Theory]
        [InlineData("not json", "$", "not valid JSON")]
        [InlineData("[]", "$", "expected an object")]
        [InlineData("<root>,\"extra\":1", "$.extra", "unknown field")]
        [InlineData("\"format\":\"shared-client-outbox\"|\"format\":\"outbox\"", "$.format", "expected \"shared-client-outbox\"")]
        [InlineData("\"format_version\":1,\"writes\"|\"format_version\":2,\"writes\"", "$.format_version", "expected 1")]
        [InlineData(",\"writes\":{\"count\":3,\"day\":20787}|", "$.writes", "missing field")]
        [InlineData("\"count\":3|\"count\":-1", "$.writes.count", "outside")]
        [InlineData("\"changes_written\":2|\"changes_written\":9", "$.batches[0].changes_written", "more changes written")]
        [InlineData("\"session\":1,|\"session\":0,", "$.batches[0].envelope.session", "outside")]
        [InlineData("\"tester\":\"K7Q2MU\"}},{|\"tester\":\"K7 Q2\"}},{", "$.batches[0].envelope.tester", "expected 1 to 64")]
        [InlineData("\"game\":\"jam\"|\"game\":\"Jam\"", "$.batches[0].envelope.game", "unknown game")]
        [InlineData("\"session_ended\":true|\"session_ended\":1", "$.batches[0].envelope.session_ended", "expected a boolean")]
        [InlineData("\"dropped_records\":0,\"events\":[{\"client_time_s\":1796000000,\"event\":\"session_start\"}|\"dropped_records\":-1,\"events\":[{\"client_time_s\":1796000000,\"event\":\"session_start\"}", "$.batches[0].envelope.dropped_records", "outside")]
        [InlineData("\"format\":\"puzzle-play-data\"|\"format\":\"x\"", "$.batches[0].envelope.format", "expected \"puzzle-play-data\"")]
        [InlineData("\"format\":\"puzzle-play-data\",\"format_version\":1|\"format\":\"puzzle-play-data\",\"format_version\":2", "$.batches[0].envelope.format_version", "expected 1")]
        [InlineData("{\"client_time_s\":1796000000,\"event\":\"session_start\"}|{\"client_time_s\":-1,\"event\":\"session_start\"}", "$.batches[0].envelope.events[0]", "names itself")]
        [InlineData("\"changes\":5,|\"changes\":6,", "$.batches[0].envelope.changes", "make 5")]
        [InlineData("\"changes\":5,|\"changes\":2147483652,", "$.batches[0].envelope.changes", "outside")]
        [InlineData("{\"client_time_s\":1796000000,\"event\":\"session_start\"}|{\"client_time_s\":1796000000,\"name\":\"session_start\"}", "$.batches[0].envelope.events[0]", "names itself")]
        [InlineData("\"records\":[\"{\\\"r\\\":1}\"]|\"records\":[7]", "$.batches[0].envelope.records[0]", "expected a string")]
        [InlineData("\"notice\":\"greybox-1\",\"opened_at_s\":1796000000|\"notice\":\"greybox-1\",\"opened_at_s\":1796000000,\"extra\":true", "$.batches[0].envelope.extra", "unknown field")]
        [InlineData("\"changes_written\":2,\"envelope\"|\"changes_written\":2,\"more\":0,\"envelope\"", "$.batches[0].more", "unknown field")]
        public void A_file_that_breaks_the_format_is_refused_at_its_path(string change, string path, string message)
        {
            FileLoadResult<Outbox> read = OutboxText.Read(Changed(OutboxText.Write(Sample()), change));

            IReadOnlyList<FileProblem> problems = Assert.IsType<FileLoadResult<Outbox>.Invalid>(read).Problems;
            Assert.Contains(problems, problem => problem.Path == path && problem.Message.Contains(message, StringComparison.Ordinal));
        }

        [Fact]
        public void Sessions_out_of_order_or_an_open_batch_before_the_newest_are_refused()
        {
            string text = OutboxText.Write(Sample());
            string swapped = text.Replace("\"session\":1,", "\"session\":9,", StringComparison.Ordinal);
            string openFirst = text.Replace("\"session_ended\":true", "\"session_ended\":false", StringComparison.Ordinal).Replace("\"changes\":5,", "\"changes\":4,", StringComparison.Ordinal);

            Assert.Contains(Problems(swapped), problem => problem.Path == "$.batches" && problem.Message.Contains("rise", StringComparison.Ordinal));
            Assert.Contains(Problems(openFirst), problem => problem.Path == "$.batches" && problem.Message.Contains("only the newest", StringComparison.Ordinal));
            Assert.Contains(Problems(text.Replace("\"session\":3,", "\"session\":1,", StringComparison.Ordinal)), problem => problem.Path == "$.batches");
        }

        [Fact]
        public void A_batch_that_claims_more_changes_than_a_count_can_grow_from_is_refused_not_thrown()
        {
            string text = OutboxText.Write(Sample());
            string huge = text
                .Replace("\"changes\":5,", "\"changes\":1073741829,", StringComparison.Ordinal)
                .Replace("\"dropped_events\":0,\"dropped_records\":0,\"events\":[{\"client_time_s\":1796000000,", "\"dropped_events\":1073741824,\"dropped_records\":0,\"events\":[{\"client_time_s\":1796000000,", StringComparison.Ordinal);

            Assert.NotEqual(text, huge);
            Assert.Contains(Problems(huge), problem => problem.Path == "$.batches[0].envelope.changes" && problem.Message.Contains("at most 1073741823", StringComparison.Ordinal));
        }

        [Fact]
        public void A_batch_written_to_its_last_change_reads_back()
        {
            Outbox written = Confirmed(Outbox.Empty.Opened(Session(1), Header(), At(0)).WithEvent(AnalyticsEvents.SessionStart(At(0))), At(1));

            Outbox read = Loaded(OutboxText.Write(written));

            Assert.Equal(1, read.Batches[0].ChangesWritten);
            Assert.False(read.Batches[0].IsWritePending);
        }

        [Fact]
        public void A_full_outbox_reads_back_within_the_readers_limit()
        {
            Outbox full = Outbox.Empty.Opened(Session(1), Header(), At(0)).WithRecord(new string('"', (Outbox.MaxContentBytes / 2) - 2));
            string text = OutboxText.Write(full);

            Outbox read = Loaded(text);

            Assert.Equal(Outbox.MaxContentBytes - 2, full.ContentBytes);
            Assert.True(text.Length < JsonReader.MaxInputBytes);
            Assert.Equal(full.ContentBytes, read.ContentBytes);
        }

        /// <summary>
        /// Two batches: session 1, ended, five changes made (three events, a record and the close) and its first two
        /// written; session 3, open, with one event; and three writes on one day. Its text holds "session_ended":true once,
        /// for session 1, and "changes":5 once.
        /// </summary>
        private static Outbox Sample()
        {
            Outbox outbox = Confirmed(
                Outbox.Empty
                    .Opened(Session(1), Header(), At(0))
                    .WithEvent(AnalyticsEvents.SessionStart(At(0)))
                    .WithRecord("""{"r":1}"""),
                At(1));
            StartedWrite unreachable = Begin(outbox.WithEvent(AnalyticsEvents.Stall(At(2))), At(2));
            outbox = unreachable.Outbox.Reported(unreachable.Write, SinkResult.Unreachable)
                .WithEvent(AnalyticsEvents.Stall(At(3)))
                .Opened(Session(3), Header(), At(4_000))
                .WithEvent(AnalyticsEvents.SessionStart(At(4_000)));
            StartedWrite refused = Begin(outbox, At(4_001));
            return refused.Outbox.Reported(refused.Write, SinkResult.Refused);
        }

        /// <summary>
        /// The text with one change: "&lt;root&gt;,rest" adds rest at the end of the root object; "old|new" replaces the
        /// first old with new; a change with neither is the whole text.
        /// </summary>
        private static string Changed(string text, string change)
        {
            if (change.StartsWith("<root>", StringComparison.Ordinal))
            {
                return text.Insert(text.Length - 1, change.Substring("<root>".Length));
            }

            int bar = change.IndexOf('|', StringComparison.Ordinal);
            if (bar < 0)
            {
                return change;
            }

            string old = change.Substring(0, bar);
            int at = text.IndexOf(old, StringComparison.Ordinal);
            Assert.True(at >= 0, "The sample's text has no \"" + old + "\".");
            return text.Remove(at, old.Length).Insert(at, change.Substring(bar + 1));
        }

        private static Outbox Loaded(string text) => Assert.IsType<FileLoadResult<Outbox>.Loaded>(OutboxText.Read(text)).Value;

        private static IReadOnlyList<FileProblem> Problems(string text) => Assert.IsType<FileLoadResult<Outbox>.Invalid>(OutboxText.Read(text)).Problems;
    }
}
