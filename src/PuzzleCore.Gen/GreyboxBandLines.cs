using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PuzzleCore.Bot;
using PuzzleCore.Jam;
using PuzzleCore.Packs;
using PuzzleCore.Randomness;
using PuzzleCore.Records;
using PuzzleCore.Search;

namespace PuzzleCore.Gen
{
    /// <summary>Which of a couple's two boards (Q88): form A covers the first, form B the second. Closed set.</summary>
    public enum CoupleBoard
    {
        First,
        Second,
    }

    /// <summary>Which levels a figure counts: the boards covered, the same boards plain, or the difference. Closed set.</summary>
    public enum BandLevels
    {
        Covered,
        Plain,
        CoveredMinusPlain,
    }

    /// <summary>
    /// A board's counts as the late-near-miss row reads them (Q95 row 2: near misses are counted only on boards where a fail
    /// can land at cleared_permille 700 or more). A fail fills every bay with no three of one colour, so each colour in the
    /// bays, one or two of it, leaves at least three minus that many of it on the board (a colour's vehicles come in
    /// threes). The fewest vehicles a fail can leave on the board are 3 × ⌈bays / 2⌉ − bays, two of a colour to a bay pair:
    /// the latest a fail can land is that bound, if the level has the ⌈bays / 2⌉ colours it needs. It is a count, blind to
    /// the board's geometry, so it can only say too often that a late fail is possible, never too rarely.
    /// </summary>
    public sealed record BoardFacts
    {
        public BoardFacts(int vehicles, int bays, int colours, int slack)
        {
            if (vehicles < 3 || bays < 1 || colours < 1 || colours * 3 > vehicles || slack < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(vehicles), "A board has vehicles in threes of each colour, at least one bay, and slack 0 or more.");
            }

            Vehicles = vehicles;
            Bays = bays;
            Colours = colours;
            Slack = slack;
        }

        public int Vehicles { get; }

        public int Bays { get; }

        public int Colours { get; }

        /// <summary>The bays above PeakPar.</summary>
        public int Slack { get; }

        /// <summary>The highest cleared_permille a fail can show by the count above; None when no fail can fill the bays.</summary>
        public Option<int> LatestFailPerMille
        {
            get
            {
                int coloursInBays = (Bays + 1) / 2;
                if (coloursInBays > Colours)
                {
                    return Option.None<int>();
                }

                int leftOnBoard = (3 * coloursInBays) - Bays;
                return Option.Some(BandStatistics.PerMilleOf(Vehicles - leftOnBoard, Vehicles));
            }
        }

        /// <summary>Whether a fail can land at cleared_permille 700 or more on this board.</summary>
        public bool LateFailPossible => LatestFailPerMille.TryGet(out int latest) && latest >= LotSim.LateFailFrom;
    }

    /// <summary>
    /// A board of the greybox test: a couple's first or second board, its counts, and its level in each form, covered and
    /// plain. Build it with named arguments: the covered and the plain level are of one type.
    /// </summary>
    public sealed record BandBoard(int Couple, CoupleBoard Board, BoardFacts Facts, SimReportLevel Covered, SimReportLevel Plain)
    {
        /// <summary>The board's level of the given kind.</summary>
        public SimReportLevel LevelOf(BandLevels levels) => levels switch
        {
            BandLevels.Covered => Covered,
            BandLevels.Plain => Plain,
            _ => throw new ArgumentOutOfRangeException(nameof(levels), levels, "A board has a covered and a plain level."),
        };
    }

    /// <summary>A figure's count: its hits out of its whole. Build it with named arguments.</summary>
    public sealed record FigureCounts(long Hits, long Whole);

    /// <summary>A band's line applied to a figure: the band's row (Q95), its line and the verdict; beside players when the row is judged on testers.</summary>
    public sealed record BandCheck(string Band, BandLine Line, BandVerdict Verdict, bool BesidePlayers);

    /// <summary>
    /// One figure the bots give: its measure's fixed name, the profile, the levels, the slack it is limited to (None for every
    /// board), its count (None for a difference), its estimate, and the band checks it feeds.
    /// </summary>
    public sealed record BandFigure(
        string Measure,
        BotProfileId Profile,
        BandLevels Levels,
        Option<int> Slack,
        Option<FigureCounts> Counts,
        BandEstimate Estimate,
        ReadOnlyArray<BandCheck> Checks);

    /// <summary>A profile's fails and near misses on the boards of one kind, by tenth of cleared_permille (0-9).</summary>
    public sealed record TenthCounts(BotProfileId Profile, BandLevels Levels, ReadOnlyArray<int> Fails, ReadOnlyArray<int> NearMisses);

    /// <summary>
    /// How many of a form's levels Planner3 failed at least once, of how many: the levels whose first failed run sim writes as
    /// a record. Build it with named arguments: both are counts of levels.
    /// </summary>
    public sealed record FailRecordLevels(PackId Form, int Levels, int Of);

    /// <summary>The bot-side lines of the greybox bands, with what they were computed from.</summary>
    public sealed record GreyboxBotLines(
        PackId Pack,
        ReadOnlyArray<BandBoard> Boards,
        ReadOnlyArray<BandFigure> Figures,
        ReadOnlyArray<TenthCounts> Tenths,
        ReadOnlyArray<FailRecordLevels> FailRecords,
        int RunsPerLevel);

    /// <summary>The bot-side lines, or the first problem with the files they would come from. Closed set.</summary>
    public abstract record GreyboxBotLinesResult
    {
        private GreyboxBotLinesResult()
        {
        }

        public sealed record Computed(GreyboxBotLines Lines) : GreyboxBotLinesResult;

        /// <summary>The problem in the user's words.</summary>
        public sealed record Invalid(string Problem) : GreyboxBotLinesResult;
    }

    /// <summary>
    /// One greybox form's files: its pack, its presentation file, sim's report of it, and the level texts sim played, in slot
    /// order (the {levelId}.pc-lot files sim's greybox route writes beside its reports). The texts tie sim's report to the
    /// pack's boards: a report carries level ids, kinds and rungs, which another build of the same pack id can share.
    /// </summary>
    public sealed record GreyboxFormFiles(PackFile Pack, PresentationFile Presentation, SimReport Sim, ReadOnlyArray<string> PlayedTexts);

    /// <summary>
    /// The greybox bands' bot-side lines (P13, Q95), rehearsed on sim's runs before testers exist: from sim's reports on both
    /// forms and the forms' pack and presentation files. Only the couples count (the warm-up, levels 1-11, is outside the
    /// bands); each of their 80 boards is covered in one form and plain in the other, so the covered and plain figures count
    /// the same boards. The reference bot is Planner3 (Q40), whose figures carry the band checks; Greedy and Planner1 are
    /// shown beside it, as P5 showed them. Every figure is bot scale, not a player prediction.
    /// <list type="bullet">
    /// <item>near_miss_of_fails: the shared near miss (the +1 spare would have won) per fail: row 1's bot condition, at least
    /// 500‰ of Planner3's covered fails, and row 5's, below 300‰ is the bad side; also by slack (measure 1).</item>
    /// <item>late_of_near_misses: near misses at cleared_permille 700 or more, per near miss, on the boards where a fail can
    /// land that late (<see cref="BoardFacts"/>): Planner3's figure beside row 2 (more than 500‰ is good), which players
    /// decide.</item>
    /// <item>retry_won: the next free retry's win rate of a bot that remembers nothing (<see cref="BandStatistics.RetryOf"/>),
    /// beside row 4 (more than 800‰ is the bad side), which players decide: a player remembers the covers a failed attempt
    /// lifted (Q42), a bot does not, so the bot's figure is the retry without that memory.</item>
    /// <item>won_of_runs: the first attempt's win rate; deduction_of_fails and capacity_of_fails: Planner3's covered fails by
    /// fail cause, the screens pay-to-peek compares (Q96, descriptive).</item>
    /// </list>
    /// </summary>
    public static class GreyboxBandLines
    {
        /// <summary>The profiles whose figures are shown, the reference last; Expert never fails.</summary>
        public static ReadOnlyArray<BotProfileId> Profiles { get; } = ReadOnlyArray.Of(BotProfileId.Greedy, BotProfileId.Planner1, BotProfileId.Planner3);

        /// <summary>Q95 row 1: Planner3's near misses are at least 50% of its fails on the covered boards.</summary>
        public static BandLine CoreWorksNearMiss { get; } = new(permille: 500, goodWhen: GoodWhen.AtLeast);

        /// <summary>Q95 row 5: near misses below 30% of covered fails mean an unfair core.</summary>
        public static BandLine UnfairCoreNearMiss { get; } = new(permille: 300, goodWhen: GoodWhen.AtLeast);

        /// <summary>Q95 row 2: more than 50% of covered near misses land at cleared_permille 700 or more.</summary>
        public static BandLine LateNearMiss { get; } = new(permille: 500, goodWhen: GoodWhen.Above);

        /// <summary>Q95 row 4: a next free retry that wins more than 80% rebuilds the fail too cheaply.</summary>
        public static BandLine CheapRetry { get; } = new(permille: 800, goodWhen: GoodWhen.AtMost);

        public static GreyboxBotLinesResult Of(PackId pack, GreyboxFormFiles formA, GreyboxFormFiles formB)
        {
            Option<string> problem = FormProblem(pack, GreyboxForm.A, formA);
            if (!problem.HasValue)
            {
                problem = FormProblem(pack, GreyboxForm.B, formB);
            }

            if (problem.TryGet(out string? formProblem))
            {
                return new GreyboxBotLinesResult.Invalid(formProblem);
            }

            if (formA.Pack.Levels.Count != formB.Pack.Levels.Count || formA.Pack.Levels.Count < GreyboxPlan.WarmUpSlots + 2 || (formA.Pack.Levels.Count - GreyboxPlan.WarmUpSlots) % 2 != 0)
            {
                return new GreyboxBotLinesResult.Invalid("the forms do not hold the warm-up and the same couples: " + Number(formA.Pack.Levels.Count) + " and " + Number(formB.Pack.Levels.Count) + " levels");
            }

            var boards = new List<BandBoard>();
            for (int slot = GreyboxPlan.WarmUpSlots; slot < formA.Pack.Levels.Count; slot++)
            {
                CoupleBoard board = (slot - GreyboxPlan.WarmUpSlots) % 2 == 0 ? CoupleBoard.First : CoupleBoard.Second;
                (GreyboxFormFiles covered, GreyboxFormFiles plain) = board == CoupleBoard.First ? (formA, formB) : (formB, formA);
                if (covered.Presentation.Levels[slot].Grade.Kind != LevelKind.Think || plain.Presentation.Levels[slot].Grade.Kind != LevelKind.Plan)
                {
                    return new GreyboxBotLinesResult.Invalid(
                        "slot " + Number(slot) + " is not covered in form " + (board == CoupleBoard.First ? "A" : "B") + " and plain in the other, as the forms' design has it");
                }

                if (!FactsOf(covered, plain, slot).TryGet(out BoardFacts? facts))
                {
                    return new GreyboxBotLinesResult.Invalid("slot " + Number(slot) + "'s two levels are not one board: the plain text is not the covered one without its covers and tags, or the two differ in slack");
                }

                boards.Add(new BandBoard(
                    Couple: (slot - GreyboxPlan.WarmUpSlots) / 2,
                    Board: board,
                    Facts: facts,
                    Covered: covered.Sim.Levels[slot],
                    Plain: plain.Sim.Levels[slot]));
            }

            int[] runCounts = boards
                .SelectMany(board => new[] { board.Covered, board.Plain })
                .SelectMany(level => Profiles.Select(profile => level.Profiles[profile].Runs))
                .Distinct()
                .ToArray();
            if (runCounts.Length != 1 || runCounts[0] < 2)
            {
                return new GreyboxBotLinesResult.Invalid("the profiles' runs differ between levels, or are fewer than two a level");
            }

            return new GreyboxBotLinesResult.Computed(new GreyboxBotLines(
                pack,
                ReadOnlyArray.CopyOf(boards),
                FiguresOf(boards),
                ReadOnlyArray.CopyOf(TenthsOf(boards)),
                ReadOnlyArray.Of(FailRecordsOf(formA), FailRecordsOf(formB)),
                runCounts[0]));
        }

        /// <summary>
        /// The form's problem, if any: its pack id, presentation file, sim report and the texts sim played must all be the
        /// form's, level for level.
        /// </summary>
        private static Option<string> FormProblem(PackId pack, GreyboxForm form, GreyboxFormFiles files)
        {
            PackId formPack = GreyboxBuild.FormPackOf(pack, form).TryGet(out PackId found)
                ? found
                : throw new ArgumentException("The pack id leaves no room for the forms' pack ids.", nameof(pack));
            string name = "form " + formPack.Value;
            if (files.Pack.Pack != formPack || files.Presentation.Pack != formPack)
            {
                return Option.Some(name + ": the pack or presentation file is another pack's");
            }

            int levels = files.Pack.Levels.Count;
            if (files.Presentation.Levels.Count != levels || files.Sim.Levels.Count != levels || files.PlayedTexts.Count != levels)
            {
                return Option.Some(name + ": the pack, its presentation file, sim's report and the levels sim played do not hold the same levels");
            }

            for (int slot = 0; slot < levels; slot++)
            {
                PackLevel level = files.Pack.Levels[slot];
                PresentationLevel graded = files.Presentation.Levels[slot];
                SimReportLevel simulated = files.Sim.Levels[slot];
                bool sameLevel = level.Slot.Value == slot && graded.Slot.Value == slot && simulated.Slot.Value == slot
                    && graded.Level == level.Level && simulated.Id == level.Level && graded.Fingerprint == level.Fingerprint
                    && simulated.Kind == graded.Grade.Kind
                    && simulated.Rung.Equals(graded.Grade.Deduction.TryGet(out DeductionGrade.Graded? deduction) ? Option.Some(deduction.Rung) : Option.None<DeductionRung>());
                if (!sameLevel)
                {
                    return Option.Some(name + ": slot " + Number(slot) + " is not the same level in the pack, its presentation file and sim's report");
                }

                if (files.PlayedTexts[slot] != level.Text)
                {
                    return Option.Some(name + ": slot " + Number(slot) + "'s level in sim's folder is not the pack's: sim played another build");
                }
            }

            return Option.None<string>();
        }

        /// <summary>
        /// The board's counts, read from the plain level; None unless the two levels are one board: the plain level's text is
        /// the covered one's without its covers and tags, and both have the same slack.
        /// </summary>
        private static Option<BoardFacts> FactsOf(GreyboxFormFiles covered, GreyboxFormFiles plain, int slot)
        {
            string plainText = plain.Pack.Levels[slot].Text;
            if (WithoutCovers(covered.Pack.Levels[slot].Text) != plainText || !LevelOf(plainText).TryGet(out LotLevel? plainLevel))
            {
                return Option.None<BoardFacts>();
            }

            Option<int> plainSlack = SlackOf(plainLevel, plain.Presentation.Levels[slot]);
            bool sameSlack = plainSlack.HasValue && plainSlack.Equals(SlackOf(plainLevel, covered.Presentation.Levels[slot]));
            return sameSlack && plainSlack.TryGet(out int slack)
                ? Option.Some(new BoardFacts(
                    vehicles: plainLevel.VehicleCount,
                    bays: plainLevel.Bays.Value,
                    colours: plainLevel.Vehicles.Select(vehicle => vehicle.Colour).Distinct().Count(),
                    slack: slack))
                : Option.None<BoardFacts>();
        }

        /// <summary>A level text with its covers and tags taken off: the "covers=" and "clues=" lines emptied (pc-lot r=1).</summary>
        private static string WithoutCovers(string text) => string.Join("\n", text.Split('\n').Select(line =>
            line.StartsWith("covers=", StringComparison.Ordinal) ? "covers="
            : line.StartsWith("clues=", StringComparison.Ordinal) ? "clues="
            : line));

        private static Option<LotLevel> LevelOf(string text) =>
            LotText.Read(text) is LotTextResult.Read read && LotLoader.Load(read.Definition) is LoadResult.Loaded loaded
                ? Option.Some(loaded.Level)
                : Option.None<LotLevel>();

        private static Option<int> SlackOf(LotLevel level, PresentationLevel graded) =>
            graded.Grade.Plan.PeakPar.TryGet(out CapacityCount peakPar) && peakPar.Value <= level.Bays.Value
                ? Option.Some(level.Bays.Value - peakPar.Value)
                : Option.None<int>();

        /// <summary>
        /// The figures of these boards, in a fixed order: per profile, the first attempt's win rate, the near misses of fails,
        /// the late near misses on the boards where a late fail is possible and the next free retry, each covered, plain and
        /// covered minus plain; then the reference bot's near misses by slack, and its covered fails by cause. A figure whose
        /// whole is empty is left out, with its difference.
        /// </summary>
        public static ReadOnlyArray<BandFigure> FiguresOf(IReadOnlyList<BandBoard> boards) => ReadOnlyArray.CopyOf(FiguresIn(boards));

        private static IEnumerable<BandFigure> FiguresIn(IReadOnlyList<BandBoard> boards)
        {
            foreach (BotProfileId profile in Profiles)
            {
                bool reference = profile == BotProfileId.Planner3;
                foreach (BandFigure figure in Paired("won_of_runs", profile, boards, Option.None<int>(), tally => new RunCounts(Runs: tally.Runs, Whole: tally.Runs, Hits: tally.Won), BandStatistics.RateOf, SumsOf))
                {
                    yield return figure;
                }

                foreach (BandFigure figure in Paired("near_miss_of_fails", profile, boards, Option.None<int>(), tally => new RunCounts(Runs: tally.Runs, Whole: tally.Fails, Hits: tally.NearMisses), BandStatistics.ShareOf, SumsOf))
                {
                    yield return reference && figure.Levels == BandLevels.Covered
                        ? figure with { Checks = ReadOnlyArray.Of(Check("1", CoreWorksNearMiss, figure, besidePlayers: false), Check("5", UnfairCoreNearMiss, figure, besidePlayers: false)) }
                        : figure;
                }

                IReadOnlyList<BandBoard> lateBoards = boards.Where(board => board.Facts.LateFailPossible).ToList();
                foreach (BandFigure figure in Paired("late_of_near_misses", profile, lateBoards, Option.None<int>(), tally => new RunCounts(Runs: tally.Runs, Whole: tally.NearMisses, Hits: tally.LateNearMisses), BandStatistics.ShareOf, SumsOf))
                {
                    yield return reference && figure.Levels == BandLevels.Covered
                        ? figure with { Checks = ReadOnlyArray.Of(Check("2", LateNearMiss, figure, besidePlayers: true)) }
                        : figure;
                }

                foreach (BandFigure figure in Paired("retry_won", profile, boards, Option.None<int>(), tally => new RunCounts(Runs: tally.Runs, Whole: tally.Runs, Hits: tally.Won), BandStatistics.RetryOf, PairsOf))
                {
                    yield return reference && figure.Levels != BandLevels.CoveredMinusPlain
                        ? figure with { Checks = ReadOnlyArray.Of(Check("4", CheapRetry, figure, besidePlayers: true)) }
                        : figure;
                }
            }

            // Measure 1 against slack, for the reference bot.
            foreach (int slack in boards.Select(board => board.Facts.Slack).Distinct().OrderBy(slack => slack))
            {
                IReadOnlyList<BandBoard> atSlack = boards.Where(board => board.Facts.Slack == slack).ToList();
                foreach (BandFigure figure in Paired("near_miss_of_fails", BotProfileId.Planner3, atSlack, Option.Some(slack), tally => new RunCounts(Runs: tally.Runs, Whole: tally.Fails, Hits: tally.NearMisses), BandStatistics.ShareOf, SumsOf))
                {
                    yield return figure;
                }
            }

            // The screens pay-to-peek compares (Q96): Planner3's covered fails by cause, worked out by sim.
            foreach ((string measure, Func<SimTally, int> part) in new (string, Func<SimTally, int>)[] { ("deduction_of_fails", tally => tally.DeductionFails), ("capacity_of_fails", tally => tally.CapacityFails) })
            {
                if (One(BandLevels.Covered, BotProfileId.Planner3, boards, measure, Option.None<int>(), tally => new RunCounts(Runs: tally.Runs, Whole: tally.Fails, Hits: part(tally)), BandStatistics.ShareOf, SumsOf).TryGet(out BandFigure? figure))
                {
                    yield return figure;
                }
            }
        }

        /// <summary>A measure on the covered boards, the plain ones and their difference; a side whose whole is empty is left out.</summary>
        private static IEnumerable<BandFigure> Paired(
            string measure,
            BotProfileId profile,
            IReadOnlyList<BandBoard> boards,
            Option<int> slack,
            Func<SimTally, RunCounts> counts,
            Func<IEnumerable<RunCounts>, Option<BandEstimate>> estimate,
            Func<IEnumerable<RunCounts>, FigureCounts> countsOf)
        {
            Option<BandFigure> covered = One(BandLevels.Covered, profile, boards, measure, slack, counts, estimate, countsOf);
            Option<BandFigure> plain = One(BandLevels.Plain, profile, boards, measure, slack, counts, estimate, countsOf);
            foreach (Option<BandFigure> side in new[] { covered, plain })
            {
                if (side.TryGet(out BandFigure? figure))
                {
                    yield return figure;
                }
            }

            if (covered.TryGet(out BandFigure? first) && plain.TryGet(out BandFigure? second))
            {
                yield return new BandFigure(measure, profile, BandLevels.CoveredMinusPlain, slack, Option.None<FigureCounts>(), BandStatistics.Difference(first.Estimate, second.Estimate), ReadOnlyArray.Empty<BandCheck>());
            }
        }

        private static Option<BandFigure> One(
            BandLevels levels,
            BotProfileId profile,
            IReadOnlyList<BandBoard> boards,
            string measure,
            Option<int> slack,
            Func<SimTally, RunCounts> counts,
            Func<IEnumerable<RunCounts>, Option<BandEstimate>> estimate,
            Func<IEnumerable<RunCounts>, FigureCounts> countsOf)
        {
            RunCounts[] perLevel = boards.Select(board => counts(board.LevelOf(levels).Profiles[profile])).ToArray();
            FigureCounts figureCounts = countsOf(perLevel);
            return estimate(perLevel).TryGet(out BandEstimate found)
                ? Option.Some(new BandFigure(measure, profile, levels, slack, Option.Some(figureCounts), found, ReadOnlyArray.Empty<BandCheck>()))
                : Option.None<BandFigure>();
        }

        private static FigureCounts SumsOf(IEnumerable<RunCounts> levels) => new(Hits: levels.Sum(level => (long)level.Hits), Whole: levels.Sum(level => (long)level.Whole));

        /// <summary>The retry's count: the ordered pairs of two different runs on a level whose first failed, and of those the pairs whose second won.</summary>
        private static FigureCounts PairsOf(IEnumerable<RunCounts> levels) => new(
            Hits: levels.Sum(level => (long)(level.Runs - level.Hits) * level.Hits),
            Whole: levels.Sum(level => (long)(level.Runs - level.Hits) * (level.Runs - 1)));

        private static BandCheck Check(string band, BandLine line, BandFigure figure, bool besidePlayers) => new(band, line, line.VerdictOn(figure.Estimate), besidePlayers);

        private static IEnumerable<TenthCounts> TenthsOf(IReadOnlyList<BandBoard> boards)
        {
            foreach (BotProfileId profile in Profiles)
            {
                foreach (BandLevels levels in new[] { BandLevels.Covered, BandLevels.Plain })
                {
                    SimTally[] tallies = boards.Select(board => board.LevelOf(levels).Profiles[profile]).ToArray();
                    yield return new TenthCounts(
                        profile,
                        levels,
                        ReadOnlyArray.CopyOf(Enumerable.Range(0, SimTally.Tenths).Select(tenth => tallies.Sum(tally => tally.FailsByTenth[tenth]))),
                        ReadOnlyArray.CopyOf(Enumerable.Range(0, SimTally.Tenths).Select(tenth => tallies.Sum(tally => tally.NearMissesByTenth[tenth]))));
                }
            }
        }

        private static FailRecordLevels FailRecordsOf(GreyboxFormFiles form) => new(
            Form: form.Pack.Pack,
            Levels: form.Sim.Levels.Count(level => level.Profiles[BotProfileId.Planner3].Fails > 0),
            Of: form.Sim.Levels.Count);

        private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);
    }
}
