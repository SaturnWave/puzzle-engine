using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PuzzleCore.Json;
using PuzzleCore.Packs;
using PuzzleCore.Records;
using PuzzleCore.Search;

namespace PuzzleCore.Jam
{
    /// <summary>What reading a pc-lot-plan gave: the plan, a format version this engine does not read, or every problem found. Closed set.</summary>
    public abstract record LotPlanReadResult
    {
        private LotPlanReadResult()
        {
        }

        public sealed record Read(LotContentPlan Plan) : LotPlanReadResult;

        public sealed record UnsupportedVersion : LotPlanReadResult;

        /// <summary>At least one problem, in the order found, each with its JSON path.</summary>
        public sealed record Invalid(ReadOnlyArray<FileProblem> Problems) : LotPlanReadResult;
    }

    /// <summary>
    /// The pc-lot-plan JSON: Covered Lot's content plan as data (P10), written by hand and read strictly.
    /// <code>
    /// {
    ///   "format": "pc-lot-plan", "formatVersion": 1, "generatorVersion": 1, "triesPerSlot": 20,
    ///   "boards": [
    ///     { "name": "eight", "width": 8, "height": 8, "colours": 5, "sets": 7, "bays": 5, "minSlack": 0, "maxSlack": 1,
    ///       "vanShare": 250, "pillars": 3, "minBlocked": 450 } ],
    ///   "segments": [
    ///     { "slots": 20, "cycle": [
    ///       { "board": "eight" },
    ///       { "board": "eight", "covers": { "count": 3, "rung": "D2", "tags": [ "Not", "Ahead", "Touch" ] },
    ///         "gates": { "greedyAtMost": 450, "planner3AtLeast": 500, "planner3AtMost": 850 } } ] },
    ///     { "cycle": [ { "board": "eight" } ] } ]
    /// }
    /// </code>
    /// A board is a named plain-level plan (<see cref="LotPlan"/>; vanShare and minBlocked in per mille). A segment spans its
    /// slots and repeats its cycle over them; only the last may leave its slots out, and then the plan runs on without end
    /// (<see cref="LotContentPlan"/>). A cycle entry names its board and may add covers (<see cref="CoverPlan"/>) and bot
    /// gates (<see cref="LotGates"/>: each limit optional, at least one). Member order and whitespace are free. Unknown
    /// fields, values out of range, a board named twice or never used, an entry naming no board, a slack band the bays
    /// cannot hold and the other mistakes below are reported with their JSON paths; the reader never throws.
    /// </summary>
    public static class LotPlanJson
    {
        public const string Format = "pc-lot-plan";
        public const int FormatVersion = 1;

        private const int MaxTriesPerSlot = 1000;
        private const int MaxSegments = 10_000;
        private const int MaxSegmentSlots = 100_000;
        private const int MinColours = 2;
        private const int MaxSlack = 3;
        private const int MaxPillars = 6;
        private const int MinCovers = 2;
        private const int MaxCovers = 5;
        private const int MaxNameLength = 32;

        public static LotPlanReadResult Read(string text)
        {
            var problems = new List<FileProblem>();
            if (!(JsonReader.Parse(text) is JsonParseResult.Parsed parsed))
            {
                problems.Add(new FileProblem(JsonPath.Root, "not valid JSON"));
                return Invalid(problems);
            }

            JsonFields? root = JsonFields.Of(parsed.Value, JsonPath.Root, problems);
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
                return version is null ? Invalid(problems) : new LotPlanReadResult.UnsupportedVersion();
            }

            long? generatorVersion = root.RequiredInteger("generatorVersion", 1, int.MaxValue);
            long? tries = root.RequiredInteger("triesPerSlot", 1, MaxTriesPerSlot);
            List<NamedBoard> boards = ReadBoards(root, problems);
            var used = new HashSet<string>(StringComparer.Ordinal);
            List<LotSegment> segments = ReadSegments(root, boards, used, problems);
            root.RejectUnknownFields();
            foreach (NamedBoard board in boards.Where(named => !used.Contains(named.Name)))
            {
                problems.Add(new FileProblem(board.NamePath, "no segment uses the board \"" + board.Name + "\""));
            }

            if (problems.Count > 0 || generatorVersion is null || tries is null)
            {
                return Invalid(problems);
            }

            return new LotPlanReadResult.Read(new LotContentPlan(new GeneratorVersion((int)generatorVersion.Value), (int)tries.Value, ReadOnlyArray.CopyOf(segments)));
        }

        private static List<NamedBoard> ReadBoards(JsonFields root, List<FileProblem> problems)
        {
            var boards = new List<NamedBoard>();
            JsonArray? array = root.RequiredArray("boards");
            for (int index = 0; array is not null && index < array.Items.Count; index++)
            {
                JsonFields? fields = JsonFields.Of(array.Items[index], JsonPath.Index(root.PathOf("boards"), index), problems);
                if (fields is null || !ReadBoard(fields, problems).TryGet(out NamedBoard? board))
                {
                    continue;
                }

                if (boards.Any(other => other.Name == board.Name))
                {
                    fields.Report("name", "a second board named \"" + board.Name + "\"");
                    continue;
                }

                boards.Add(board);
            }

            return boards;
        }

        /// <summary>
        /// The board under its name, its plan None when a value is wrong (each reported), so entries that name it add no
        /// problem of their own; None when it has no usable name.
        /// </summary>
        private static Option<NamedBoard> ReadBoard(JsonFields fields, List<FileProblem> problems)
        {
            int before = problems.Count;
            string? name = fields.RequiredString("name");
            long? width = fields.RequiredInteger("width", LotSize.MinSide, LotSize.MaxSide);
            long? height = fields.RequiredInteger("height", LotSize.MinSide, LotSize.MaxSide);
            long? colours = fields.RequiredInteger("colours", MinColours, LotText.ColourLetters.Length);
            long? sets = fields.RequiredInteger("sets", 1, LotLoader.MaxVehicles / LotSolver.SetSize);
            long? bays = fields.RequiredInteger("bays", BayCount.MinAtLoad, BayCount.MaxAtLoad);
            long? minSlack = fields.RequiredInteger("minSlack", 0, MaxSlack);
            long? maxSlack = fields.RequiredInteger("maxSlack", 0, MaxSlack);
            long? vanShare = fields.RequiredInteger("vanShare", 0, PerMille.Whole);
            long? pillars = fields.RequiredInteger("pillars", 0, MaxPillars);
            long? minBlocked = fields.RequiredInteger("minBlocked", 0, PerMille.Whole);
            fields.RejectUnknownFields();
            if (name is not null && !IsName(name))
            {
                fields.Report("name", "expected 1-32 lowercase letters, digits and '-'");
                return Option.None<NamedBoard>();
            }

            if (sets < colours)
            {
                fields.Report("sets", "fewer sets than colours: every colour has at least one set");
            }

            if (maxSlack < minSlack)
            {
                fields.Report("maxSlack", "below minSlack");
            }

            // A set clears only with three vehicles parked at once, so PeakPar is at least 3 and the slack at most bays - 3.
            if (maxSlack > bays - LotSolver.SetSize)
            {
                fields.Report("maxSlack", "more than bays - 3: a set needs three bays at once, so PeakPar is at least 3");
            }

            if (name is null)
            {
                return Option.None<NamedBoard>();
            }

            if (problems.Count > before || width is null || height is null || colours is null || sets is null || bays is null
                || minSlack is null || maxSlack is null || vanShare is null || pillars is null || minBlocked is null)
            {
                return Option.Some(new NamedBoard(name, fields.PathOf("name"), Option.None<LotPlan>()));
            }

            var plan = new LotPlan(
                (int)width.Value,
                (int)height.Value,
                Colours: (int)colours.Value,
                Sets: (int)sets.Value,
                Bays: (int)bays.Value,
                MinSlack: (int)minSlack.Value,
                MaxSlack: (int)maxSlack.Value,
                VanShare: new PerMille((int)vanShare.Value),
                Pillars: (int)pillars.Value,
                MinBlocked: new PerMille((int)minBlocked.Value));
            return Option.Some(new NamedBoard(name, fields.PathOf("name"), Option.Some(plan)));
        }

        private static List<LotSegment> ReadSegments(JsonFields root, IReadOnlyList<NamedBoard> boards, HashSet<string> used, List<FileProblem> problems)
        {
            var segments = new List<LotSegment>();
            JsonArray? array = root.RequiredArray("segments");
            if (array is null)
            {
                return segments;
            }

            if (array.Items.Count == 0 || array.Items.Count > MaxSegments)
            {
                root.Report("segments", "a plan has 1-" + MaxSegments.ToString(CultureInfo.InvariantCulture) + " segments");
                return segments;
            }

            for (int index = 0; index < array.Items.Count; index++)
            {
                bool isLast = index == array.Items.Count - 1;
                JsonFields? fields = JsonFields.Of(array.Items[index], JsonPath.Index(root.PathOf("segments"), index), problems);
                if (fields is not null && ReadSegment(fields, isLast, boards, used, problems).TryGet(out LotSegment? segment))
                {
                    segments.Add(segment);
                }
            }

            return segments;
        }

        private static Option<LotSegment> ReadSegment(JsonFields fields, bool isLast, IReadOnlyList<NamedBoard> boards, HashSet<string> used, List<FileProblem> problems)
        {
            int before = problems.Count;
            JsonValue? slotsValue = fields.Optional("slots");
            long? slots = slotsValue is null ? null : fields.AsInteger(slotsValue, fields.PathOf("slots"), 1, MaxSegmentSlots);
            if (slotsValue is null && !isLast)
            {
                fields.Report("slots", "missing: only the last segment may run on without end");
            }

            var cycle = new List<LotSlotPlan>();
            JsonArray? entries = fields.RequiredArray("cycle");
            if (entries is not null && entries.Items.Count == 0)
            {
                fields.Report("cycle", "a cycle holds at least one entry");
            }

            // An entry past the segment's last slot would never be built: a mistake, as an unused board is.
            if (entries is not null && slots is not null && entries.Items.Count > slots)
            {
                fields.Report("cycle", "more entries than the segment's slots: the last would never be built");
            }

            for (int index = 0; entries is not null && index < entries.Items.Count; index++)
            {
                JsonFields? entry = JsonFields.Of(entries.Items[index], JsonPath.Index(fields.PathOf("cycle"), index), problems);
                if (entry is not null && ReadEntry(entry, boards, used, problems).TryGet(out LotSlotPlan? plan))
                {
                    cycle.Add(plan);
                }
            }

            fields.RejectUnknownFields();

            // An entry naming a board with a wrong value gives no plan and no problem here: the board's are reported. So
            // the segment is built only from every entry, never from a part of its cycle (an empty cycle is reported above).
            bool readEveryEntry = entries is not null && cycle.Count == entries.Items.Count;
            if (problems.Count > before || !readEveryEntry)
            {
                return Option.None<LotSegment>();
            }

            Option<int> span = slots is null ? Option.None<int>() : Option.Some((int)slots.Value);
            return Option.Some(new LotSegment(span, ReadOnlyArray.CopyOf(cycle)));
        }

        private static Option<LotSlotPlan> ReadEntry(JsonFields entry, IReadOnlyList<NamedBoard> boards, HashSet<string> used, List<FileProblem> problems)
        {
            int before = problems.Count;
            string? boardName = entry.RequiredString("board");
            JsonFields? covers = OptionalObject(entry, "covers", problems);
            JsonFields? gates = OptionalObject(entry, "gates", problems);
            entry.RejectUnknownFields();
            NamedBoard? board = boards.FirstOrDefault(named => named.Name == boardName);
            if (boardName is not null && board is null)
            {
                entry.Report("board", "no board is named \"" + boardName + "\"");
            }

            if (board is not null)
            {
                used.Add(board.Name);
            }

            Option<CoverPlan> coverPlan = covers is null ? Option.None<CoverPlan>() : ReadCovers(covers, problems);
            LotGates gatePlan = gates is null ? LotGates.None : ReadGates(gates, problems);

            // A board with a wrong value has had its problems reported where they are, not again at each entry naming it.
            if (problems.Count > before || board is null || !board.Plan.TryGet(out LotPlan? plain))
            {
                return Option.None<LotSlotPlan>();
            }

            return Option.Some(new LotSlotPlan(plain, coverPlan, gatePlan));
        }

        private static Option<CoverPlan> ReadCovers(JsonFields covers, List<FileProblem> problems)
        {
            int before = problems.Count;

            // Every board has six vehicles or more (two colours or more, a set each), so five covers always fit.
            long? count = covers.RequiredInteger("count", MinCovers, MaxCovers);
            string? rungName = covers.RequiredString("rung");
            JsonArray? tags = covers.RequiredArray("tags");
            covers.RejectUnknownFields();
            Option<DeductionRung> rung = ContractNames.RungNamed(rungName ?? string.Empty);
            if (rungName is not null && !rung.HasValue)
            {
                covers.Report("rung", "expected D1, D2 or D3");
            }

            Option<TagFamilies> families = tags is null ? Option.None<TagFamilies>() : ReadTagFamilies(covers, tags, problems);
            if (problems.Count > before || count is null || !rung.TryGet(out DeductionRung deductionRung) || !families.TryGet(out TagFamilies? allowed))
            {
                return Option.None<CoverPlan>();
            }

            return Option.Some(new CoverPlan((int)count.Value, deductionRung) { TagFamilies = allowed });
        }

        private static Option<TagFamilies> ReadTagFamilies(JsonFields covers, JsonArray tags, List<FileProblem> problems)
        {
            var named = new List<TagFamily>();
            for (int index = 0; index < tags.Items.Count; index++)
            {
                string path = JsonPath.Index(covers.PathOf("tags"), index);
                string? name = covers.AsString(tags.Items[index], path);
                if (name is null)
                {
                    continue;
                }

                if (!FamilyNamed(name).TryGet(out TagFamily family))
                {
                    problems.Add(new FileProblem(path, "expected Not, Ahead or Touch"));
                }
                else if (named.Contains(family))
                {
                    problems.Add(new FileProblem(path, "a family named twice"));
                }
                else
                {
                    named.Add(family);
                }
            }

            Option<TagFamilies> families = TagFamilies.Of(named);
            if (!families.HasValue && tags.Items.Count == 0)
            {
                covers.Report("tags", "a covered level allows at least one tag family");
            }

            return families;
        }

        private static LotGates ReadGates(JsonFields gates, List<FileProblem> problems)
        {
            string[] limits = { "greedyAtMost", "planner1AtLeast", "planner3AtLeast", "planner3AtMost" };
            bool namesALimit = limits.Any(limit => gates.Optional(limit) is not null);
            Option<PerMille> greedyAtMost = OptionalPerMille(gates, "greedyAtMost");
            Option<PerMille> planner1AtLeast = OptionalPerMille(gates, "planner1AtLeast");
            Option<PerMille> planner3AtLeast = OptionalPerMille(gates, "planner3AtLeast");
            Option<PerMille> planner3AtMost = OptionalPerMille(gates, "planner3AtMost");
            gates.RejectUnknownFields();
            if (!namesALimit)
            {
                problems.Add(new FileProblem(gates.Path, "no limit: leave the gates out instead"));
                return LotGates.None;
            }

            bool isEmptyBand = planner3AtLeast.TryGet(out PerMille low) && planner3AtMost.TryGet(out PerMille high) && high.Value < low.Value;
            if (isEmptyBand)
            {
                gates.Report("planner3AtMost", "below planner3AtLeast");
                return LotGates.None;
            }

            return new LotGates(
                greedyAtMost: greedyAtMost,
                planner1AtLeast: planner1AtLeast,
                planner3AtLeast: planner3AtLeast,
                planner3AtMost: planner3AtMost);
        }

        private static Option<PerMille> OptionalPerMille(JsonFields fields, string name)
        {
            JsonValue? value = fields.Optional(name);
            long? perMille = value is null ? null : fields.AsInteger(value, fields.PathOf(name), 0, PerMille.Whole);
            return perMille is null ? Option.None<PerMille>() : Option.Some(new PerMille((int)perMille.Value));
        }

        /// <summary>The member's object, or null when it is absent or, after a reported problem, not an object.</summary>
        private static JsonFields? OptionalObject(JsonFields parent, string name, List<FileProblem> problems)
        {
            JsonValue? value = parent.Optional(name);
            return value is null ? null : JsonFields.Of(value, parent.PathOf(name), problems);
        }

        private static Option<TagFamily> FamilyNamed(string name) => name switch
        {
            "Not" => Option.Some(TagFamily.Not),
            "Ahead" => Option.Some(TagFamily.Ahead),
            "Touch" => Option.Some(TagFamily.Touch),
            _ => Option.None<TagFamily>(),
        };

        private static bool IsName(string name) =>
            name.Length >= 1 && name.Length <= MaxNameLength && name.All(character => (character >= 'a' && character <= 'z') || (character >= '0' && character <= '9') || character == '-');

        private static LotPlanReadResult Invalid(List<FileProblem> problems) => new LotPlanReadResult.Invalid(ReadOnlyArray.CopyOf(problems));

        /// <summary>
        /// A board as the file names it, with the path of its name for problems that point back to it, and its plan, None
        /// when one of its values is wrong.
        /// </summary>
        private sealed record NamedBoard(string Name, string NamePath, Option<LotPlan> Plan);
    }
}
