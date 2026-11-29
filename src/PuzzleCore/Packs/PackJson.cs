using System.Collections.Generic;
using PuzzleCore.Json;
using PuzzleCore.Randomness;
using PuzzleCore.Records;

namespace PuzzleCore.Packs
{
    /// <summary>
    /// The pc-pack JSON (a public contract: it changes only by addition, with a version bump):
    /// <code>
    /// {
    ///   "format": "pc-pack", "formatVersion": 1, "game": "Jam", "packId": "campaign-jam", "packVersion": 1,
    ///   "rulesVersion": 1, "generatorVersion": 1,
    ///   "levels": [ { "levelId": "campaign-jam-0000", "slot": 0, "fingerprint": "&lt;64 hex&gt;", "text": "pc-lot\n…" } ],
    ///   "retired": []
    /// }
    /// </code>
    /// Retired entries have the same fields as levels. Writing gives the canonical text (<see cref="JsonWriter"/>), so a
    /// pack's bytes are the same everywhere. Reading is strict, like <see cref="RecordJson"/>: unknown fields, bad values
    /// and levels that break the <see cref="PackFile"/> rules are reported with their JSON paths.
    /// </summary>
    public static class PackJson
    {
        public const string Format = "pc-pack";
        public const int FormatVersion = 1;

        public static string Write(PackFile file)
        {
            var json = new JsonObject(new[]
            {
                new JsonMember("format", new JsonString(Format)),
                new JsonMember("formatVersion", new JsonInteger(FormatVersion)),
                new JsonMember("game", new JsonString(ContractNames.Of(file.Game))),
                new JsonMember("packId", new JsonString(file.Pack.Value)),
                new JsonMember("packVersion", new JsonInteger(file.PackVersion.Value)),
                new JsonMember("rulesVersion", new JsonInteger(file.RulesVersion)),
                new JsonMember("generatorVersion", new JsonInteger(file.GeneratorVersion.Value)),
                new JsonMember("levels", LevelsJson(file.Levels)),
                new JsonMember("retired", LevelsJson(file.Retired)),
            });
            return JsonWriter.Canonical(json);
        }

        public static PackReadResult Read(string text)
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
                return version is null ? Invalid(problems) : new PackReadResult.UnsupportedVersion();
            }

            Option<GameKind> game = ContractNames.GameNamed(root.RequiredString("game") ?? string.Empty);
            if (!game.HasValue)
            {
                root.Report("game", "unknown game");
            }

            Option<PackId> pack = PackId.Parse(root.RequiredString("packId") ?? string.Empty);
            if (!pack.HasValue)
            {
                root.Report("packId", "expected lowercase letters, digits and '-'");
            }

            long? packVersion = root.RequiredInteger("packVersion", 1, int.MaxValue);
            long? rulesVersion = root.RequiredInteger("rulesVersion", 1, int.MaxValue);
            long? generatorVersion = root.RequiredInteger("generatorVersion", 1, int.MaxValue);
            ReadOnlyArray<PackLevel> levels = ReadLevels(root, "levels", problems);
            ReadOnlyArray<PackLevel> retired = ReadLevels(root, "retired", problems);
            root.RejectUnknownFields();
            bool hasGame = game.TryGet(out GameKind gameKind);
            bool hasPack = pack.TryGet(out PackId packId);
            if (problems.Count > 0 || !hasGame || !hasPack || packVersion is null || rulesVersion is null || generatorVersion is null)
            {
                return Invalid(problems);
            }

            // Every entry parsed, so an index here is the entry's index in the file.
            foreach (PackLevelProblem problem in PackFile.LevelProblems(packId, levels, retired))
            {
                string entry = JsonPath.Index(root.PathOf(problem.List), problem.Index);
                problems.Add(new FileProblem(JsonPath.Member(entry, problem.Field), problem.Message));
            }

            if (problems.Count > 0)
            {
                return Invalid(problems);
            }

            return new PackReadResult.Read(new PackFile(
                gameKind,
                packId,
                new PackVersion((int)packVersion.Value),
                (int)rulesVersion.Value,
                new GeneratorVersion((int)generatorVersion.Value),
                levels: levels,
                retired: retired));
        }

        private static JsonValue LevelsJson(ReadOnlyArray<PackLevel> levels)
        {
            var items = new List<JsonValue>();
            foreach (PackLevel level in levels)
            {
                items.Add(new JsonObject(new[]
                {
                    new JsonMember("levelId", new JsonString(level.Level.Value)),
                    new JsonMember("slot", new JsonInteger(level.Slot.Value)),
                    new JsonMember("fingerprint", new JsonString(level.Fingerprint.Hex)),
                    new JsonMember("text", new JsonString(level.Text)),
                }));
            }

            return new JsonArray(items);
        }

        private static ReadOnlyArray<PackLevel> ReadLevels(JsonFields root, string list, List<FileProblem> problems)
        {
            var levels = new List<PackLevel>();
            JsonArray? array = root.RequiredArray(list);
            for (int index = 0; array is not null && index < array.Items.Count; index++)
            {
                JsonFields? fields = JsonFields.Of(array.Items[index], JsonPath.Index(root.PathOf(list), index), problems);
                if (fields is not null && ReadLevel(fields).TryGet(out PackLevel? level))
                {
                    levels.Add(level);
                }
            }

            return ReadOnlyArray.CopyOf(levels);
        }

        private static Option<PackLevel> ReadLevel(JsonFields fields)
        {
            Option<LevelId> id = LevelId.Parse(fields.RequiredString("levelId") ?? string.Empty);
            long? slot = fields.RequiredInteger("slot", 0, int.MaxValue);
            Option<LevelFingerprint> fingerprint = LevelFingerprint.Parse(fields.RequiredString("fingerprint") ?? string.Empty);
            string? text = fields.RequiredString("text");
            fields.RejectUnknownFields();
            if (!id.TryGet(out LevelId levelId))
            {
                fields.Report("levelId", "expected lowercase letters, digits and '-'");
            }

            if (!fingerprint.TryGet(out LevelFingerprint print))
            {
                fields.Report("fingerprint", "expected 64 lowercase hex digits");
            }

            return id.HasValue && slot is not null && fingerprint.HasValue && text is not null
                ? Option.Some(new PackLevel(levelId, new LevelIndex((int)slot.Value), print, text))
                : Option.None<PackLevel>();
        }

        private static PackReadResult Invalid(List<FileProblem> problems) =>
            new PackReadResult.Invalid(ReadOnlyArray.CopyOf(problems));
    }
}
