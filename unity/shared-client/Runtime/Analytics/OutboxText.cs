#nullable enable
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PuzzleCore.Json;

namespace SharedClient.Analytics
{
    /// <summary>
    /// The outbox as the game keeps it in a file: canonical JSON with the format and its version, the writes of the latest
    /// UTC day, and the batches, oldest first, each as its envelope (<see cref="Envelope"/>) beside the changes its last
    /// confirmed write held. Reading is strict, as the engine's records are: an unknown member, a wrong kind, a bad value or
    /// a broken rule (sessions rising, only the newest batch open, no more changes written than made) is a problem with its
    /// JSON path, and the game decides what to do with a file it cannot read.
    /// </summary>
    public static class OutboxText
    {
        public const string Format = "shared-client-outbox";

        public const int FormatVersion = 1;

        public static string Write(Outbox outbox) => JsonWriter.Canonical(new JsonObject(new[]
        {
            new JsonMember("format", new JsonString(Format)),
            new JsonMember("format_version", new JsonInteger(FormatVersion)),
            new JsonMember("writes", new JsonObject(new[]
            {
                new JsonMember("day", new JsonInteger(outbox.Writes.Day.Number)),
                new JsonMember("count", new JsonInteger(outbox.Writes.Writes)),
            })),
            new JsonMember("batches", new JsonArray(outbox.Batches.Select(batch => new JsonObject(new[]
            {
                new JsonMember("changes_written", new JsonInteger(batch.ChangesWritten)),
                new JsonMember("envelope", Envelope.Json(batch)),
            })))),
        }));

        public static FileLoadResult<Outbox> Read(string text)
        {
            var problems = new List<FileProblem>();
            if (!(JsonReader.Parse(text) is JsonParseResult.Parsed parsed))
            {
                problems.Add(new FileProblem(JsonPath.Root, "not valid JSON"));
                return new FileLoadResult<Outbox>.Invalid(problems);
            }

            JsonFields? root = JsonFields.Of(parsed.Value, JsonPath.Root, problems);
            if (root is null)
            {
                return new FileLoadResult<Outbox>.Invalid(problems);
            }

            string? format = root.RequiredString("format");
            if (format is not null && format != Format)
            {
                root.Report("format", "expected \"" + Format + "\"");
            }

            long? version = root.RequiredInteger("format_version", 0, int.MaxValue);
            if (version is not null && version != FormatVersion)
            {
                root.Report("format_version", "expected " + FormatVersion.ToString(CultureInfo.InvariantCulture));
            }

            DayWriteCount? writes = Writes(root);
            IReadOnlyList<OutboxBatch> batches = Batches(root, problems);
            root.RejectUnknownFields();
            if (problems.Count > 0 || !(writes is DayWriteCount count))
            {
                return new FileLoadResult<Outbox>.Invalid(problems);
            }

            if (!InOrder(batches))
            {
                problems.Add(new FileProblem(root.PathOf("batches"), "the game sessions rise, oldest first, and only the newest batch is open"));
                return new FileLoadResult<Outbox>.Invalid(problems);
            }

            return new FileLoadResult<Outbox>.Loaded(Outbox.Restore(batches, count));
        }

        private static DayWriteCount? Writes(JsonFields root)
        {
            JsonFields? writes = root.RequiredObject("writes");
            if (writes is null)
            {
                return null;
            }

            long? day = writes.RequiredInteger("day", 0, long.MaxValue);
            long? count = writes.RequiredInteger("count", 0, int.MaxValue);
            writes.RejectUnknownFields();
            return day is long dayNumber && count is long writeCount
                ? new DayWriteCount(new SharedClient.UtcDay(dayNumber), checked((int)writeCount))
                : (DayWriteCount?)null;
        }

        private static IReadOnlyList<OutboxBatch> Batches(JsonFields root, List<FileProblem> problems)
        {
            var batches = new List<OutboxBatch>();
            JsonArray? array = root.RequiredArray("batches");
            for (int index = 0; array is not null && index < array.Items.Count; index++)
            {
                JsonFields? entry = JsonFields.Of(array.Items[index], JsonPath.Index(root.PathOf("batches"), index), problems);
                if (entry is null)
                {
                    continue;
                }

                long? changesWritten = entry.RequiredInteger("changes_written", 0, int.MaxValue);
                JsonValue? envelope = entry.Required("envelope");
                entry.RejectUnknownFields();
                OutboxBatch? batch = envelope is null ? null : Envelope.Read(envelope, entry.PathOf("envelope"), problems);
                if (batch is null || !(changesWritten is long written))
                {
                    continue;
                }

                if (written > batch.Changes)
                {
                    entry.Report("changes_written", "more changes written than the batch has made");
                    continue;
                }

                batches.Add(batch.WrittenUpTo(checked((int)written)));
            }

            return batches;
        }

        private static bool InOrder(IReadOnlyList<OutboxBatch> batches)
        {
            for (int index = 0; index < batches.Count; index++)
            {
                bool rises = index == 0 || batches[index].Session.Value > batches[index - 1].Session.Value;
                bool isOpenOnlyIfNewest = batches[index].State == BatchState.Closed || index == batches.Count - 1;
                if (!rises || !isOpenOnlyIfNewest)
                {
                    return false;
                }
            }

            return true;
        }
    }
}
