using System.Collections.Generic;
using PuzzleCore.Json;
using PuzzleCore.Randomness;
using PuzzleCore.Records;

namespace PuzzleCore.Packs
{
    /// <summary>
    /// The pc-pack-map JSON, {newPackId}.pack-map.json (Q120; a public contract: it changes only by addition, with a version
    /// bump):
    /// <code>
    /// {
    ///   "format": "pc-pack-map", "formatVersion": 1, "game": "Jam",
    ///   "oldPackId": "campaign-jam", "oldPackVersion": 1, "newPackId": "campaign-jam-2", "newPackVersion": 2,
    ///   "slots": [
    ///     { "slot": 0, "oldLevelId": "campaign-jam-0000", "newLevelId": "campaign-jam-2-0000" },
    ///     { "slot": 1, "oldLevelId": "campaign-jam-0001" },
    ///     { "slot": 2, "newLevelId": "campaign-jam-2-0002" }
    ///   ]
    /// }
    /// </code>
    /// Each slot names the level each version has there and leaves out a version that has none, never writing null: both
    /// ids for a mapped slot, the old one alone for a level that leaves the map, the new one alone for a level the new
    /// version adds. Writing gives the canonical text (<see cref="JsonWriter"/>). Reading is strict, like
    /// <see cref="PackJson"/>: unknown fields, bad values and slots that break the <see cref="PackMap"/> rules are reported
    /// with their JSON paths, and the reader never throws.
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
                new JsonMember("oldPackId", new JsonString(map.OldPack.Value)),
                new JsonMember("oldPackVersion", new JsonInteger(map.OldVersion.Value)),
                new JsonMember("newPackId", new JsonString(map.NewPack.Value)),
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

            Option<PackId> oldPack = PackIdOf(root, "oldPackId");
            long? oldVersion = root.RequiredInteger("oldPackVersion", 1, int.MaxValue);
            Option<PackId> newPack = PackIdOf(root, "newPackId");
            long? newVersion = root.RequiredInteger("newPackVersion", 1, int.MaxValue);
            ReadOnlyArray<PackMapSlot> slots = ReadSlots(root, problems);
            root.RejectUnknownFields();
            bool hasGame = game.TryGet(out GameKind gameKind);
            bool hasOldPack = oldPack.TryGet(out PackId oldPackId);
            bool hasNewPack = newPack.TryGet(out PackId newPackId);
            if (problems.Count > 0 || !hasGame || !hasOldPack || !hasNewPack || oldVersion is null || newVersion is null)
            {
                return Invalid(problems);
            }

            if (newPackId == oldPackId)
            {
                root.Report("newPackId", "a changed pack gets a new pack id");
            }

            if (newVersion.Value <= oldVersion.Value)
            {
                root.Report("newPackVersion", "the new version is above the released one");
            }

            // Every slot parsed, so an index here is the slot's index in the file.
            foreach (PackMapProblem problem in PackMap.SlotProblems(oldPackId, newPackId, slots))
            {
                string entry = JsonPath.Index(root.PathOf("slots"), problem.Index);
                problems.Add(new FileProblem(JsonPath.Member(entry, problem.Field), problem.Message));
            }

            if (problems.Count > 0)
            {
                return Invalid(problems);
            }

            return new PackMapReadResult.Read(new PackMap(
                gameKind,
                oldPack: oldPackId,
                oldVersion: new PackVersion((int)oldVersion.Value),
                newPack: newPackId,
                newVersion: new PackVersion((int)newVersion.Value),
                slots: slots));
        }

        private static JsonValue SlotsJson(ReadOnlyArray<PackMapSlot> slots)
        {
            var items = new List<JsonValue>();
            foreach (PackMapSlot slot in slots)
            {
                var members = new List<JsonMember> { new JsonMember("slot", new JsonInteger(slot.Slot.Value)) };
                if (slot.OldLevelIfAny.TryGet(out LevelId oldLevel))
                {
                    members.Add(new JsonMember("oldLevelId", new JsonString(oldLevel.Value)));
                }

                if (slot.NewLevelIfAny.TryGet(out LevelId newLevel))
                {
                    members.Add(new JsonMember("newLevelId", new JsonString(newLevel.Value)));
                }

                items.Add(new JsonObject(members));
            }

            return new JsonArray(items);
        }

        private static Option<PackId> PackIdOf(JsonFields root, string name)
        {
            Option<PackId> pack = PackId.Parse(root.RequiredString(name) ?? string.Empty);
            if (!pack.HasValue)
            {
                root.Report(name, IdAlphabet);
            }

            return pack;
        }

        private static ReadOnlyArray<PackMapSlot> ReadSlots(JsonFields root, List<FileProblem> problems)
        {
            var slots = new List<PackMapSlot>();
            JsonArray? array = root.RequiredArray("slots");
            for (int index = 0; array is not null && index < array.Items.Count; index++)
            {
                JsonFields? fields = JsonFields.Of(array.Items[index], JsonPath.Index(root.PathOf("slots"), index), problems);
                if (fields is not null && ReadSlot(fields, problems).TryGet(out PackMapSlot? slot))
                {
                    slots.Add(slot);
                }
            }

            return ReadOnlyArray.CopyOf(slots);
        }

        private static Option<PackMapSlot> ReadSlot(JsonFields fields, List<FileProblem> problems)
        {
            long? slot = fields.RequiredInteger("slot", 0, int.MaxValue);
            bool oldRead = TryOptionalLevel(fields, "oldLevelId", out Option<LevelId> oldLevel);
            bool newRead = TryOptionalLevel(fields, "newLevelId", out Option<LevelId> newLevel);
            fields.RejectUnknownFields();
            if (slot is null || !oldRead || !newRead)
            {
                return Option.None<PackMapSlot>();
            }

            var index = new LevelIndex((int)slot.Value);
            bool hasOld = oldLevel.TryGet(out LevelId oldId);
            bool hasNew = newLevel.TryGet(out LevelId newId);
            if (hasOld && hasNew)
            {
                return Option.Some<PackMapSlot>(new PackMapSlot.Mapped(index, oldId, newId));
            }

            if (hasOld)
            {
                return Option.Some<PackMapSlot>(new PackMapSlot.Dropped(index, oldId));
            }

            if (hasNew)
            {
                return Option.Some<PackMapSlot>(new PackMapSlot.Added(index, newId));
            }

            problems.Add(new FileProblem(fields.Path, "a slot names its old level, its new level or both"));
            return Option.None<PackMapSlot>();
        }

        /// <summary>The optional level id: None when it is absent; false after reporting a value that is no level id.</summary>
        private static bool TryOptionalLevel(JsonFields fields, string name, out Option<LevelId> level)
        {
            level = Option.None<LevelId>();
            JsonValue? value = fields.Optional(name);
            if (value is null)
            {
                return true;
            }

            string? text = fields.AsString(value, fields.PathOf(name));
            if (text is null)
            {
                return false;
            }

            if (!LevelId.Parse(text).TryGet(out LevelId id))
            {
                fields.Report(name, IdAlphabet);
                return false;
            }

            level = Option.Some(id);
            return true;
        }

        private static PackMapReadResult Invalid(List<FileProblem> problems) =>
            new PackMapReadResult.Invalid(ReadOnlyArray.CopyOf(problems));
    }
}
