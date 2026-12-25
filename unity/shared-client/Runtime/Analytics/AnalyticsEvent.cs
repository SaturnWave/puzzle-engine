#nullable enable
using System.Collections.Generic;
using PuzzleCore.Json;

namespace SharedClient.Analytics
{
    /// <summary>
    /// The events of the shared analytics schema (shared-design.md §5) that the package builds. New events are added at the
    /// end. Not built yet: proof_result and share_card_tap, which come with the features that log them. Closed set.
    /// </summary>
    public enum EventName
    {
        SessionStart,
        SessionEnd,
        LevelStart,
        LevelEnd,
        FailDetail,
        Stall,
        OfferShown,
        OfferResult,
        SelfBlame,
        PencilMarks,
        InsightUsed,
        GoldChange,
        AdRewarded,
        IapPurchase,
        InterstitialShown,
        RemoveAdsPurchased,
        GameError,
    }

    /// <summary>
    /// One analytics event, as one flat JSON object: its name under "event", the moment the phone's clock gave when it
    /// happened under "client_time_s" (whole seconds since 1970-01-01 00:00 UTC), and the fields the schema gives it.
    /// Only <see cref="AnalyticsEvents"/> builds one, so each event has its schema's fields. Immutable.
    /// </summary>
    public sealed class AnalyticsEvent
    {
        public const string NameMember = "event";

        public const string TimeMember = "client_time_s";

        internal AnalyticsEvent(EventName name, UtcInstant at, IEnumerable<JsonMember> fields)
        {
            var members = new List<JsonMember>
            {
                new JsonMember(NameMember, new JsonString(EventWords.Of(name))),
                new JsonMember(TimeMember, new JsonInteger(at.UnixSeconds)),
            };
            members.AddRange(fields);
            Name = name;
            At = at;
            Json = new JsonObject(members);
        }

        public EventName Name { get; }

        public UtcInstant At { get; }

        /// <summary>The event as it is kept and sent; its canonical text is <see cref="JsonWriter.Canonical"/> of it.</summary>
        public JsonObject Json { get; }
    }
}
