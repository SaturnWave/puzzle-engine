#nullable enable
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PuzzleCore;
using PuzzleCore.Json;
using PuzzleCore.Records;

namespace SharedClient.Analytics
{
    /// <summary>
    /// A batch as it is sent (Q91): one JSON object holding the format and its version; the header (the game, the build,
    /// the tester, the notice's version and when consent was given, in whole seconds since 1970 UTC); the game session's
    /// number and the second its batch opened; whether the session had ended; the batch's change count, which only rises
    /// from one write of it to the next; the events and the records the outbox could not keep; the events; and the
    /// records, each the exact text RecordJson wrote, held as a JSON string so it arrives byte for byte. A destination
    /// stores its canonical text (<see cref="JsonWriter.Canonical"/>), which the outbox's file keeps too.
    /// </summary>
    public static class Envelope
    {
        public const string Format = "puzzle-play-data";

        public const int FormatVersion = 1;

        /// <summary>
        /// The most changes a batch read back may have made: half an int's range, so a batch that goes on growing on the phone
        /// can never overflow its count, whatever a damaged file claimed.
        /// </summary>
        public const int MaxChanges = int.MaxValue / 2;

        public static JsonObject Json(OutboxBatch batch) => new JsonObject(new[]
        {
            Text("format", Format),
            Whole("format_version", FormatVersion),
            Text("game", EventWords.Of(batch.Header.Game)),
            Text("build", batch.Header.Build.Text),
            Text("tester", batch.Header.Tester.Text),
            Text("notice", batch.Header.Notice.Text),
            Whole("consent_given_at_s", batch.Header.ConsentGivenAt.UnixSeconds),
            Whole("session", batch.Session.Value),
            Whole("opened_at_s", batch.OpenedAt.UnixSeconds),
            new JsonMember("session_ended", batch.State == BatchState.Closed ? JsonBoolean.True : JsonBoolean.False),
            Whole("changes", batch.Changes),
            Whole("dropped_events", batch.DroppedEvents),
            Whole("dropped_records", batch.DroppedRecords),
            new JsonMember("events", new JsonArray(batch.Events)),
            new JsonMember("records", new JsonArray(batch.Records.Select(record => new JsonString(record)))),
        });

        /// <summary>
        /// The batch an envelope holds, read strictly: an unknown member, a wrong kind, a bad value, or a change count other
        /// than its items, drops and close make, is a problem with its JSON path, and gives null. Each event must be an
        /// object that names its event and its moment; its other fields are kept as they were written, under whatever
        /// schema the build that wrote them had. The batch comes back with no change written; the outbox's file says how
        /// many were.
        /// </summary>
        internal static OutboxBatch? Read(JsonValue value, string path, List<FileProblem> problems)
        {
            int problemsBefore = problems.Count;
            JsonFields? fields = JsonFields.Of(value, path, problems);
            if (fields is null)
            {
                return null;
            }

            string? format = fields.RequiredString("format");
            if (format is not null && format != Format)
            {
                fields.Report("format", "expected \"" + Format + "\"");
            }

            long? version = fields.RequiredInteger("format_version", 0, int.MaxValue);
            if (version is not null && version != FormatVersion)
            {
                fields.Report("format_version", "expected " + FormatVersion.ToString(CultureInfo.InvariantCulture));
            }

            Option<GameKind> game = Named(fields, "game", EventWords.GameNamed, "unknown game");
            Option<BuildName> build = Named(fields, "build", BuildName.Parse, "expected 1 to 64 of letters, digits, '.', '_', '+' and '-'");
            Option<TesterId> tester = Named(fields, "tester", TesterId.Parse, "expected 1 to 64 of letters, digits, '_' and '-'");
            Option<NoticeVersion> notice = Named(fields, "notice", NoticeVersion.Parse, "expected 1 to 64 of letters, digits, '.', '_' and '-'");
            long? consentGivenAt = fields.RequiredInteger("consent_given_at_s", 0, long.MaxValue);
            long? session = fields.RequiredInteger("session", 1, int.MaxValue);
            long? openedAt = fields.RequiredInteger("opened_at_s", 0, long.MaxValue);
            bool? ended = RequiredBoolean(fields, "session_ended");
            long? changes = fields.RequiredInteger("changes", 0, int.MaxValue);
            long? droppedEvents = fields.RequiredInteger("dropped_events", 0, int.MaxValue);
            long? droppedRecords = fields.RequiredInteger("dropped_records", 0, int.MaxValue);
            IReadOnlyList<JsonObject> events = Events(fields, problems);
            IReadOnlyList<string> records = Records(fields, problems);
            fields.RejectUnknownFields();

            if (problems.Count != problemsBefore
                || !game.TryGet(out GameKind gameKind)
                || !build.TryGet(out BuildName buildName)
                || !tester.TryGet(out TesterId testerId)
                || !notice.TryGet(out NoticeVersion noticeVersion)
                || !(consentGivenAt is long consentSeconds)
                || !(session is long sessionNumber)
                || !(openedAt is long openedSeconds)
                || !(ended is bool hasEnded)
                || !(changes is long changeCount)
                || !(droppedEvents is long eventsDropped)
                || !(droppedRecords is long recordsDropped))
            {
                return null;
            }

            long made = events.Count + records.Count + eventsDropped + recordsDropped + (hasEnded ? 1L : 0L);
            if (made != changeCount || made > MaxChanges)
            {
                fields.Report("changes", "the items, drops and close make " + made.ToString(CultureInfo.InvariantCulture) + ", at most "
                    + MaxChanges.ToString(CultureInfo.InvariantCulture));
                return null;
            }

            var header = new EnvelopeHeader(gameKind, buildName, testerId, noticeVersion, new UtcInstant(consentSeconds));
            return OutboxBatch.Restore(
                new GameSessionNumber(checked((int)sessionNumber)),
                new UtcInstant(openedSeconds),
                header,
                events,
                records,
                new OutboxBatch.Dropped(checked((int)eventsDropped), checked((int)recordsDropped)),
                hasEnded ? BatchState.Closed : BatchState.Open);
        }

        private static IReadOnlyList<JsonObject> Events(JsonFields fields, List<FileProblem> problems)
        {
            var events = new List<JsonObject>();
            JsonArray? array = fields.RequiredArray("events");
            for (int index = 0; array is not null && index < array.Items.Count; index++)
            {
                string itemPath = JsonPath.Index(fields.PathOf("events"), index);
                if (!(array.Items[index] is JsonObject item))
                {
                    problems.Add(new FileProblem(itemPath, "expected an object, found " + array.Items[index].KindName));
                    continue;
                }

                bool namesItself = item.Find(AnalyticsEvent.NameMember) is JsonString;
                bool hasMoment = item.Find(AnalyticsEvent.TimeMember) is JsonInteger moment && moment.Value >= 0;
                if (!namesItself || !hasMoment)
                {
                    problems.Add(new FileProblem(itemPath, "an event names itself under \"event\" and its moment under \"client_time_s\""));
                    continue;
                }

                events.Add(item);
            }

            return events;
        }

        private static IReadOnlyList<string> Records(JsonFields fields, List<FileProblem> problems)
        {
            var records = new List<string>();
            JsonArray? array = fields.RequiredArray("records");
            for (int index = 0; array is not null && index < array.Items.Count; index++)
            {
                string? record = fields.AsString(array.Items[index], JsonPath.Index(fields.PathOf("records"), index));
                if (record is not null)
                {
                    records.Add(record);
                }
            }

            return records;
        }

        private static Option<T> Named<T>(JsonFields fields, string name, System.Func<string, Option<T>> parse, string expected)
        {
            string? text = fields.RequiredString(name);
            if (text is null)
            {
                return Option.None<T>();
            }

            Option<T> parsed = parse(text);
            if (!parsed.HasValue)
            {
                fields.Report(name, expected);
            }

            return parsed;
        }

        private static bool? RequiredBoolean(JsonFields fields, string name)
        {
            JsonValue? value = fields.Required(name);
            if (value is JsonBoolean boolean)
            {
                return boolean.Value;
            }

            if (value is not null)
            {
                fields.Report(name, "expected a boolean, found " + value.KindName);
            }

            return null;
        }

        private static JsonMember Text(string name, string value) => new JsonMember(name, new JsonString(value));

        private static JsonMember Whole(string name, long value) => new JsonMember(name, new JsonInteger(value));
    }
}
