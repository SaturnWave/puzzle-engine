#nullable enable
using NUnit.Framework;
using PuzzleCore;
using PuzzleCore.Json;
using PuzzleCore.Records;
using PuzzleMeta;
using SharedClient.Analytics;

namespace SharedClient.Tests
{
    /// <summary>
    /// The analytics events and the outbox inside Unity, under the culture of the run (TestCulture, CultureGuardTests): the
    /// rules the engine's .NET tests pin in full (tests/PuzzleCore.Tests/SharedClient), checked once more on Unity's
    /// compiler and runtime, where a negative amount or a record's text would show a culture or an encoding slip.
    /// </summary>
    public sealed class AnalyticsInUnityTests
    {
        private const long Start = 1_796_000_000;

        [Test]
        public void A_spend_of_gold_is_written_with_an_ascii_minus_whatever_the_culture()
        {
            AnalyticsEvent change = AnalyticsEvents.GoldChange(At(0), GoldSource.Rewind, amount: new Gold(50), balance: new Gold(150));

            Assert.That(
                JsonWriter.Canonical(change.Json),
                Is.EqualTo("{\"amount\":-50,\"balance\":150,\"client_time_s\":1796000000,\"event\":\"gold_change\",\"source\":\"rewind\"}"));
        }

        [Test]
        public void The_outbox_file_reads_back_with_its_records_byte_for_byte()
        {
            const string record = "{\"note\":\"é 😀 \\\"q\\\"\"}\n";
            Outbox outbox = Outbox.Empty
                .Opened(new GameSessionNumber(2), Header(), At(0))
                .WithEvent(AnalyticsEvents.SessionStart(At(0)))
                .WithRecord(record);
            string text = OutboxText.Write(outbox);

            FileLoadResult<Outbox> read = OutboxText.Read(text);

            Assert.That(read, Is.TypeOf<FileLoadResult<Outbox>.Loaded>());
            Outbox loaded = ((FileLoadResult<Outbox>.Loaded)read).Value;
            Assert.That(OutboxText.Write(loaded), Is.EqualTo(text));
            Assert.That(loaded.Batches[0].Records[0], Is.EqualTo(record));
        }

        [Test]
        public void A_confirmed_write_of_an_ended_session_lets_its_batch_go()
        {
            Outbox outbox = Outbox.Empty
                .Opened(new GameSessionNumber(1), Header(), At(0))
                .WithEvent(AnalyticsEvents.Stall(At(30)))
                .Opened(new GameSessionNumber(2), Header(), At(4_000));
            Option<StartedWrite> next = outbox.StartWrite(At(4_001), new DailyWriteCap(20));

            Assert.That(next.TryGet(out StartedWrite? started), Is.True);
            Assert.That(started!.Write.Key, Is.EqualTo("K7Q2MU-1-1796000000"));
            Assert.That(started.Outbox.StartWrite(At(4_002), new DailyWriteCap(20)).HasValue, Is.False);
            Assert.That(started.Outbox.Reported(started.Write, SinkResult.Done).Batches.Count, Is.EqualTo(1));
        }

        private static UtcInstant At(long seconds) => new UtcInstant(Start + seconds);

        private static EnvelopeHeader Header() =>
            new EnvelopeHeader(GameKind.Jam, BuildName.Parse("0.12.0").Or(default), TesterId.Parse("K7Q2MU").Or(default), NoticeVersion.Parse("greybox-1").Or(default), At(-10_000));
    }
}
