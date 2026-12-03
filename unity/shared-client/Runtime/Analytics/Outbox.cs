#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using PuzzleCore;
using PuzzleCore.Json;

namespace SharedClient.Analytics
{
    /// <summary>
    /// The events and records waiting on the phone to be sent (Q91): one batch per game session, oldest first. Each write
    /// sends a batch whole under the batch's own key, so a later write of it replaces what an earlier one stored; a batch
    /// leaves only once its session has ended and a write of all of it is confirmed. Nothing is ever lost to a failed
    /// write: the batch waits for the next. Immutable: each step gives the outbox after it, which the game keeps in a file
    /// (<see cref="OutboxText"/>) and gives back when the app starts again.
    /// <list type="bullet">
    /// <item>Bounded: the batches hold at most <see cref="MaxContentBytes"/> of events and records in all. An item that
    /// would go beyond is not kept, and its batch counts it as dropped, which its envelope reports.</item>
    /// <item>Capped: at most a given number of writes start on one UTC day; every write counts, whatever its result.</item>
    /// </list>
    /// The outbox starts nothing itself: nothing exists before the tester agrees to send their play data, and the game
    /// creates the outbox only then.
    /// </summary>
    public sealed class Outbox
    {
        /// <summary>
        /// The most bytes of events and records (UTF-8, as they stand in an envelope) all batches hold together: 2 MiB, well
        /// inside the strict JSON reader's 4 MiB and Cloud Save's 5 MiB a player.
        /// </summary>
        public const int MaxContentBytes = 2 * 1024 * 1024;

        private Outbox(IReadOnlyList<OutboxBatch> batches, DayWriteCount writes)
        {
            Batches = batches;
            Writes = writes;
        }

        /// <summary>An outbox with no batch and no write.</summary>
        public static Outbox Empty { get; } = new Outbox(Array.Empty<OutboxBatch>(), DayWriteCount.None);

        /// <summary>The batches, oldest game session first. Only the newest can be open.</summary>
        public IReadOnlyList<OutboxBatch> Batches { get; }

        /// <summary>The writes started on the UTC day of the latest one.</summary>
        public DayWriteCount Writes { get; }

        /// <summary>The bytes of events and records the batches hold together.</summary>
        public int ContentBytes => Batches.Aggregate(0, (sum, batch) => checked(sum + batch.ContentBytes));

        /// <summary>
        /// The game session <paramref name="session"/> is under way, its events and records sent under
        /// <paramref name="header"/>. A new session closes the batch of the session before it, if still open, and opens its
        /// own, opened at <paramref name="at"/>. Its own batch already open, nothing changes: a relaunch inside a session
        /// goes on with the session's batch and the header it opened with. A session never goes back, and an ended one
        /// never opens again.
        /// </summary>
        public Outbox Opened(GameSessionNumber session, EnvelopeHeader header, UtcInstant at)
        {
            if (session == default)
            {
                throw new ArgumentException("A batch belongs to a numbered game session.", nameof(session));
            }

            if (!(Newest() is OutboxBatch newest))
            {
                return With(Batches.Append(OutboxBatch.Open(session, at, header)), Writes);
            }

            if (newest.Session.Value > session.Value)
            {
                throw new ArgumentException("Game sessions only move forward.", nameof(session));
            }

            if (newest.Session == session)
            {
                return newest.State == BatchState.Open
                    ? this
                    : throw new ArgumentException("An ended game session's batch never opens again.", nameof(session));
            }

            return With(Batches.Take(Batches.Count - 1).Append(newest.Closed()).Append(OutboxBatch.Open(session, at, header)), Writes);
        }

        /// <summary>An event of the open game session, kept unless the outbox is full. Without an open batch it throws: open one first.</summary>
        public Outbox WithEvent(AnalyticsEvent analyticsEvent)
        {
            OutboxBatch open = OpenBatch();
            int bytes = Utf8Bytes(JsonWriter.Canonical(analyticsEvent.Json));
            return WithNewest(HasRoomFor(bytes) ? open.WithEvent(analyticsEvent.Json, bytes) : open.WithDropped());
        }

        /// <summary>
        /// An attempt's record, the exact text RecordJson wrote, kept unless the outbox is full. Without an open batch it
        /// throws: open one first.
        /// </summary>
        public Outbox WithRecord(string recordJson)
        {
            OutboxBatch open = OpenBatch();
            int bytes = Utf8Bytes(JsonWriter.Canonical(new JsonString(recordJson)));
            return WithNewest(HasRoomFor(bytes) ? open.WithRecord(recordJson, bytes) : open.WithDropped());
        }

        /// <summary>The open game session ended: its batch takes nothing more, and leaves once a write of all of it is confirmed.</summary>
        public Outbox Closed() =>
            Newest() is OutboxBatch newest && newest.State == BatchState.Open ? WithNewest(newest.Closed()) : this;

        /// <summary>
        /// The write to start at <paramref name="now"/>: the oldest batch with a change no confirmed write holds, whole, as
        /// it stands. None when every batch is written, or when <paramref name="cap"/> writes have started on now's UTC
        /// day. The game reports each write it starts, whatever its result, to <see cref="Reported"/>.
        /// </summary>
        public Option<PendingWrite> NextWrite(UtcInstant now, DailyWriteCap cap)
        {
            if (cap.Value < 1)
            {
                throw new ArgumentException("A daily cap allows at least one write; a default value allows none.", nameof(cap));
            }

            if (Writes.On(now.Day) >= cap.Value)
            {
                return Option.None<PendingWrite>();
            }

            OutboxBatch? pending = Batches.FirstOrDefault(batch => batch.IsWritePending);
            return pending is null
                ? Option.None<PendingWrite>()
                : Option.Some(new PendingWrite(pending.Session, pending.OpenedAt, pending.Changes, pending.Key, JsonWriter.Canonical(Envelope.Json(pending))));
        }

        /// <summary>
        /// What became of <paramref name="write"/>, reported at <paramref name="at"/>. Every write counts toward the cap of
        /// at's UTC day. A confirmed write marks its batch written up to the changes it held, and a batch whose session has
        /// ended leaves once all of it is written. A refused or unreachable write changes no batch: it waits for the next.
        /// </summary>
        public Outbox Reported(PendingWrite write, SinkResult result, UtcInstant at)
        {
            bool confirmed = result switch
            {
                SinkResult.Done => true,
                SinkResult.Refused => false,
                SinkResult.Unreachable => false,
                _ => throw new ArgumentOutOfRangeException(nameof(result), result, "Unknown sink result."),
            };
            var writes = new DayWriteCount(at.Day, checked(Writes.On(at.Day) + 1));
            if (!confirmed)
            {
                return With(Batches, writes);
            }

            var batches = new List<OutboxBatch>(Batches.Count);
            foreach (OutboxBatch batch in Batches)
            {
                bool isWritten = batch.Session == write.Session && batch.OpenedAt == write.OpenedAt;
                OutboxBatch updated = isWritten ? batch.WrittenUpTo(write.Changes) : batch;
                if (!updated.HasLeft)
                {
                    batches.Add(updated);
                }
            }

            return With(batches, writes);
        }

        /// <summary>
        /// The outbox as a file kept it: refused unless the sessions rise, only the newest batch is open, no batch claims
        /// more changes written than it has, and the writes' count is not negative.
        /// </summary>
        internal static Outbox Restore(IReadOnlyList<OutboxBatch> batches, DayWriteCount writes)
        {
            for (int index = 1; index < batches.Count; index++)
            {
                if (batches[index].Session.Value <= batches[index - 1].Session.Value)
                {
                    throw new ArgumentException("An outbox's game sessions rise, oldest first.", nameof(batches));
                }
            }

            if (batches.Take(Math.Max(0, batches.Count - 1)).Any(batch => batch.State == BatchState.Open))
            {
                throw new ArgumentException("Only the newest batch of an outbox can be open.", nameof(batches));
            }

            return new Outbox(batches.ToList(), writes);
        }

        internal static int Utf8Bytes(string text) => Encoding.UTF8.GetByteCount(text);

        private OutboxBatch? Newest() => Batches.Count == 0 ? null : Batches[Batches.Count - 1];

        private OutboxBatch OpenBatch() =>
            Newest() is OutboxBatch newest && newest.State == BatchState.Open
                ? newest
                : throw new InvalidOperationException("No game session's batch is open: open one with Opened first.");

        private bool HasRoomFor(int bytes) => checked(ContentBytes + bytes) <= MaxContentBytes;

        private Outbox WithNewest(OutboxBatch newest) => With(Batches.Take(Batches.Count - 1).Append(newest), Writes);

        private static Outbox With(IEnumerable<OutboxBatch> batches, DayWriteCount writes) => new Outbox(batches.ToList(), writes);
    }

    /// <summary>Whether a game session's batch still takes events and records. Closed set.</summary>
    public enum BatchState
    {
        Open,
        Closed,
    }

    /// <summary>
    /// One game session's events and records, with the header they are sent under. <see cref="Changes"/> counts what has
    /// happened to the batch, each item kept or dropped and its close, so a write holds the batch as it stood at one count,
    /// and a write is pending while the last confirmed one held fewer changes than there are. Immutable.
    /// </summary>
    public sealed class OutboxBatch
    {
        private OutboxBatch(
            GameSessionNumber session,
            UtcInstant openedAt,
            EnvelopeHeader header,
            IReadOnlyList<JsonObject> events,
            IReadOnlyList<string> records,
            int dropped,
            BatchState state,
            int changesWritten,
            int contentBytes)
        {
            Session = session;
            OpenedAt = openedAt;
            Header = header;
            Events = events;
            Records = records;
            Dropped = dropped;
            State = state;
            ChangesWritten = changesWritten;
            ContentBytes = contentBytes;
        }

        public GameSessionNumber Session { get; }

        /// <summary>When the batch opened, by the phone's clock; with the tester and the session it makes the batch's key.</summary>
        public UtcInstant OpenedAt { get; }

        public EnvelopeHeader Header { get; }

        /// <summary>The session's events, in the order they happened, each as <see cref="AnalyticsEvent.Json"/>.</summary>
        public IReadOnlyList<JsonObject> Events { get; }

        /// <summary>The session's attempt records, each the exact text RecordJson wrote, in the order the attempts ended.</summary>
        public IReadOnlyList<string> Records { get; }

        /// <summary>The events and records the outbox could not keep, being full.</summary>
        public int Dropped { get; }

        public BatchState State { get; }

        /// <summary>The changes the last confirmed write held: 0 before any.</summary>
        public int ChangesWritten { get; }

        /// <summary>The bytes of the batch's events and records, as they stand in its envelope.</summary>
        public int ContentBytes { get; }

        /// <summary>Each item kept or dropped, and the close.</summary>
        public int Changes => checked(Events.Count + Records.Count + Dropped + (State == BatchState.Closed ? 1 : 0));

        /// <summary>Whether a change is not yet held by a confirmed write.</summary>
        public bool IsWritePending => ChangesWritten < Changes;

        /// <summary>
        /// The key the batch is written under: the tester, the game session and the second the batch opened, as
        /// "K7Q2MU-3-1796000000", so no two batches share one even when a session's number comes back after the outbox was
        /// lost. A destination may put its own prefix before it.
        /// </summary>
        public string Key => string.Concat(
            Header.Tester.Text,
            "-",
            Session.Value.ToString(CultureInfo.InvariantCulture),
            "-",
            OpenedAt.UnixSeconds.ToString(CultureInfo.InvariantCulture));

        /// <summary>Whether the batch is done with: its session ended and a write of all of it confirmed.</summary>
        internal bool HasLeft => State == BatchState.Closed && !IsWritePending;

        internal static OutboxBatch Open(GameSessionNumber session, UtcInstant openedAt, EnvelopeHeader header) =>
            new OutboxBatch(session, openedAt, header, Array.Empty<JsonObject>(), Array.Empty<string>(), 0, BatchState.Open, 0, 0);

        /// <summary>A batch as a file kept it, its bytes counted again. Refused when it claims more changes written than it has.</summary>
        internal static OutboxBatch Restore(
            GameSessionNumber session,
            UtcInstant openedAt,
            EnvelopeHeader header,
            IReadOnlyList<JsonObject> events,
            IReadOnlyList<string> records,
            int dropped,
            BatchState state,
            int changesWritten)
        {
            int eventBytes = events.Aggregate(0, (sum, item) => checked(sum + Outbox.Utf8Bytes(JsonWriter.Canonical(item))));
            int recordBytes = records.Aggregate(0, (sum, item) => checked(sum + Outbox.Utf8Bytes(JsonWriter.Canonical(new JsonString(item)))));
            int bytes = checked(eventBytes + recordBytes);
            var batch = new OutboxBatch(session, openedAt, header, events.ToList(), records.ToList(), dropped, state, changesWritten, bytes);
            if (dropped < 0 || changesWritten < 0 || changesWritten > batch.Changes)
            {
                throw new ArgumentException("A batch never drops fewer than none, nor has more changes written than made.");
            }

            return batch;
        }

        internal OutboxBatch WithEvent(JsonObject item, int bytes) =>
            new OutboxBatch(Session, OpenedAt, Header, Events.Append(item).ToList(), Records, Dropped, State, ChangesWritten, checked(ContentBytes + bytes));

        internal OutboxBatch WithRecord(string item, int bytes) =>
            new OutboxBatch(Session, OpenedAt, Header, Events, Records.Append(item).ToList(), Dropped, State, ChangesWritten, checked(ContentBytes + bytes));

        internal OutboxBatch WithDropped() =>
            new OutboxBatch(Session, OpenedAt, Header, Events, Records, checked(Dropped + 1), State, ChangesWritten, ContentBytes);

        internal OutboxBatch Closed() =>
            new OutboxBatch(Session, OpenedAt, Header, Events, Records, Dropped, BatchState.Closed, ChangesWritten, ContentBytes);

        internal OutboxBatch WrittenUpTo(int changes) =>
            new OutboxBatch(Session, OpenedAt, Header, Events, Records, Dropped, State, Math.Max(ChangesWritten, changes), ContentBytes);
    }

    /// <summary>One write the outbox asks for: a batch, whole, as it stood at one count of its changes.</summary>
    public sealed class PendingWrite
    {
        internal PendingWrite(GameSessionNumber session, UtcInstant openedAt, int changes, string key, string body)
        {
            Session = session;
            OpenedAt = openedAt;
            Changes = changes;
            Key = key;
            Body = body;
        }

        public GameSessionNumber Session { get; }

        public UtcInstant OpenedAt { get; }

        /// <summary>The batch's key (<see cref="OutboxBatch.Key"/>).</summary>
        public string Key { get; }

        /// <summary>The batch's envelope as canonical JSON text (<see cref="Envelope"/>): what the destination stores under the key.</summary>
        public string Body { get; }

        internal int Changes { get; }
    }

    /// <summary>The most writes the outbox starts on one UTC day (Q91). At least 1; default(DailyWriteCap) allows none and is refused.</summary>
    public readonly struct DailyWriteCap : IEquatable<DailyWriteCap>
    {
        public DailyWriteCap(int value)
        {
            if (value < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "A daily cap allows at least one write.");
            }

            Value = value;
        }

        public int Value { get; }

        public bool Equals(DailyWriteCap other) => Value == other.Value;

        public override bool Equals(object? obj) => obj is DailyWriteCap other && Equals(other);

        public override int GetHashCode() => Value;

        public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);

        public static bool operator ==(DailyWriteCap left, DailyWriteCap right) => left.Equals(right);

        public static bool operator !=(DailyWriteCap left, DailyWriteCap right) => !left.Equals(right);
    }

    /// <summary>
    /// The writes started on one UTC day: the day and its count, kept together so a count is never read for another day.
    /// Only the day of the latest write is kept; any other day reads as none, also when the clock went back.
    /// </summary>
    public readonly struct DayWriteCount : IEquatable<DayWriteCount>
    {
        public DayWriteCount(UtcDay day, int writes)
        {
            if (writes < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(writes), writes, "A count of writes is never negative.");
            }

            Day = day;
            Writes = writes;
        }

        /// <summary>No write yet.</summary>
        public static DayWriteCount None => new DayWriteCount(new UtcDay(0), 0);

        public UtcDay Day { get; }

        public int Writes { get; }

        /// <summary>The writes started on <paramref name="day"/>: this count on its own day, and none on any other.</summary>
        public int On(UtcDay day) => day == Day ? Writes : 0;

        public bool Equals(DayWriteCount other) => Day == other.Day && Writes == other.Writes;

        public override bool Equals(object? obj) => obj is DayWriteCount other && Equals(other);

        public override int GetHashCode() => unchecked((Day.GetHashCode() * 397) ^ Writes);

        public override string ToString() => string.Concat(Writes.ToString(CultureInfo.InvariantCulture), " writes on ", Day.ToString());

        public static bool operator ==(DayWriteCount left, DayWriteCount right) => left.Equals(right);

        public static bool operator !=(DayWriteCount left, DayWriteCount right) => !left.Equals(right);
    }
}
