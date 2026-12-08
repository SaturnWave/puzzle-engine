using System;
using System.Collections.Generic;
using PuzzleCore.Json;
using PuzzleCore.Randomness;
using PuzzleCore.Records;

namespace PuzzleCore.Packs
{
    /// <summary>
    /// The pc-pack-map JSON, {packId}.v{newPackVersion}.pack-map.json (Q120, Q155; a public contract: it changes only by
    /// addition, with a version bump):
    /// <code>
    /// {
    ///   "format": "pc-pack-map", "formatVersion": 1, "game": "Jam",
    ///   "packId": "campaign-jam", "oldPackVersion": 1, "newPackVersion": 2,
    ///   "slots": [
    ///     { "slot": 0, "change": "Kept" },
    ///     { "slot": 1, "change": "Dropped" },
    ///     { "slot": 2, "change": "Added" }
    ///   ]
    /// }
    /// </code>
    /// One entry for each slot either version has a level at, in strictly ascending order: "Kept" when both versions have
    /// one, "Dropped" when only the released version has, "Added" when only the new one has. A slot's level has the same
    /// id in every version, {packId}-{slot:0000}, so the file names no level id. Writing gives the canonical text
    /// (<see cref="JsonWriter"/>). Reading is strict, like <see cref="PackJson"/>: unknown fields, bad values, and a header
    /// or slots that break the <see cref="PackMap"/> rules are reported with their JSON paths, and the reader never throws.
    /// </summary>
    public static class PackMapJson
    {
        public const string Format = "pc-pack-map";
        public const int FormatVersion = 1;

        private const string IdAlphabet = "expected lowercase letters, digits and '-'";

        public static string Write(PackMap map)
        {
            var json = new JsonObject(new[]
            {
                new JsonMember("format", new JsonString(Format)),
                new JsonMember("formatVersion", new JsonInteger(FormatVersion)),
                new JsonMember("game", new JsonString(ContractNames.Of(map.Game))),
                new JsonMember("packId", new JsonString(map.Pack.Value)),
                new JsonMember("oldPackVersion", new JsonInteger(map.OldVersion.Value)),
                new JsonMember("newPackVersion", new JsonInteger(map.NewVersion.Value)),
                new JsonMember("slots", SlotsJson(map.Slots)),
            });
            return JsonWriter.Canonical(json);
        }

        public static PackMapReadResult Read(string text)
        {
            var problems = new List<FileProblem>();
            if (!(JsonReader.Parse(text) is JsonParseResult.Parsed parsed))
            {
                problems.Add(new FileProblem("$", "not valid JSON"));
                return Invalid(problems);
            }

            JsonFields? root = JsonFields.Of(parsed.Value, "$", problems);
            if (root is null)
            {
                return Invalid(problems);
            }

            string? format = root.RequiredString("format");
            long? version = root.RequiredInteger("formatVersion", 0, int.MaxValue);
            if (format != Format)
            {
                root.Report("format", "expected \"" + Format + "\"");
                return Invalid(problems);
            }

            if (version != FormatVersion)
            {
                return version is null ? Invalid(problems) : new PackMapReadResult.UnsupportedVersion();
            }

            Option<GameKind> game = ContractNames.GameNamed(root.RequiredString("game") ?? string.Empty);
            if (!game.HasValue)
            {
                root.Report("game", "unknown game");
            }

            Option<PackId> pack = PackId.Parse(root.RequiredString("packId") ?? string.Empty);
            if (!pack.HasValue)
            {
                root.Report("packId", IdAlphabet);
            }

            long? oldVersion = root.RequiredInteger("oldPackVersion", 1, int.MaxValue);
            long? newVersion = root.RequiredInteger("newPackVersion", 1, int.MaxValue);
            ReadOnlyArray<PackMapSlot> slots = ReadSlots(root, problems);
            root.RejectUnknownFields();
            bool hasGame = game.TryGet(out GameKind gameKind);
            bool hasPack = pack.TryGet(out PackId packId);
            if (problems.Count > 0 || !hasGame || !hasPack || oldVersion is null || newVersion is null)
            {
                return Invalid(problems);
            }

            var released = new PackVersion((int)oldVersion.Value);
            var next = new PackVersion((int)newVersion.Value);
            foreach (PackMapHeaderProblem problem in PackMap.HeaderProblems(packId, released, next))
            {
                root.Report(problem.Field, problem.Message);
            }

            // Every slot parsed, so an index here is the slot's index in the file.
            foreach (PackMapProblem problem in PackMap.SlotProblems(packId, slots))
            {
                string entry = JsonPath.Index(root.PathOf("slots"), problem.Index);
                problems.Add(new FileProblem(JsonPath.Member(entry, problem.Field), problem.Message));
            }

            if (problems.Count > 0)
            {
                return Invalid(problems);
            }

            return new PackMapReadResult.Read(new PackMap(gameKind, packId, oldVersion: released, newVersion: next, slots: slots));
        }

        private static JsonValue SlotsJson(ReadOnlyArray<PackMapSlot> slots)
        {
            var items = new List<JsonValue>();
            foreach (PackMapSlot slot in slots)
            {
                items.Add(new JsonObject(new[]
                {
                    new JsonMember("slot", new JsonInteger(slot.Slot.Value)),
                    new JsonMember("change", new JsonString(NameOf(slot.Change))),
                }));
            }

            return new JsonArray(items);
        }

        private static ReadOnlyArray<PackMapSlot> ReadSlots(JsonFields root, List<FileProblem> problems)
        {
            var slots = new List<PackMapSlot>();
            JsonArray? array = root.RequiredArray("slots");
            for (int index = 0; array is not null && index < array.Items.Count; index++)
            {
                JsonFields? fields = JsonFields.Of(array.Items[index], JsonPath.Index(root.PathOf("slots"), index), problems);
                if (fields is not null && ReadSlot(fields).TryGet(out PackMapSlot? slot))
                {
                    slots.Add(slot);
                }
            }

            return ReadOnlyArray.CopyOf(slots);
        }

        private static Option<PackMapSlot> ReadSlot(JsonFields fields)
        {
            long? slot = fields.RequiredInteger("slot", 0, int.MaxValue);
            string? name = fields.RequiredString("change");
            Option<SlotChange> change = ChangeNamed(name ?? string.Empty);
            if (name is not null && !change.HasValue)
            {
                fields.Report("change", "expected \"Kept\", \"Dropped\" or \"Added\"");
            }

            fields.RejectUnknownFields();
            return slot is not null && change.TryGet(out SlotChange known)
                ? Option.Some(new PackMapSlot(new LevelIndex((int)slot.Value), known))
                : Option.None<PackMapSlot>();
        }

        /// <summary>The change's name in the file. Never the enum's ToString or ordinal.</summary>
        private static string NameOf(SlotChange change) => change switch
        {
            SlotChange.Kept => "Kept",
            SlotChange.Dropped => "Dropped",
            SlotChange.Added => "Added",
            _ => throw new ArgumentOutOfRangeException(nameof(change), change, "Unknown slot change."),
        };

        private static Option<SlotChange> ChangeNamed(string name)
        {
            foreach (SlotChange change in new[] { SlotChange.Kept, SlotChange.Dropped, SlotChange.Added })
            {
                if (string.Equals(NameOf(change), name, StringComparison.Ordinal))
                {
                    return Option.Some(change);
                }
            }

            return Option.None<SlotChange>();
        }

        private static PackMapReadResult Invalid(List<FileProblem> problems) =>
            new PackMapReadResult.Invalid(ReadOnlyArray.CopyOf(problems));
    }
}
