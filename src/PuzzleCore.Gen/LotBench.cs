using System;
using System.Collections.Generic;
using System.Linq;
using PuzzleCore.Bot;
using PuzzleCore.Bot.Jam;
using PuzzleCore.Jam;
using PuzzleCore.Play;
using PuzzleCore.Randomness;
using PuzzleCore.Records;
using PuzzleCore.Rules;
using PuzzleCore.Search;

namespace PuzzleCore.Gen
{
    /// <summary>
    /// What the bench measures (TC16): per level, the generator's PeakPar solve and the coverer's grade and uniqueness
    /// checks; per fail position, the fail screen's near miss and rewind reach and the analytics' fail cause. Closed set.
    /// </summary>
    public enum BenchCheck
    {
        PeakPar,
        Grade,
        Uniqueness,
        NearMiss,
        RewindReach,
        FailCause,
    }

    /// <summary>A built level of the bench pack.</summary>
    public sealed record BenchLevel(LevelIndex Slot, LevelId Id, BuiltLevel Built);

    /// <summary>A slot of the bench pack the builder rejected, with its reason.</summary>
    public sealed record BenchReject(LevelIndex Slot, BuildFailure Reason);

    /// <summary>The bench pack as built: its levels and its rejected slots, each in slot order.</summary>
    public sealed record BenchBuild(int Slots, ReadOnlyArray<BenchLevel> Levels, ReadOnlyArray<BenchReject> Rejected);

    /// <summary>A fail position: a bot's first failed run on a bench level, played to its fail.</summary>
    public sealed record BenchFail(BenchLevel Level, BotProfile Profile, int Run, Attempt<LotState, Exit, ExitRejection> Attempt, ReadOnlyArray<Exit> Moves);

    /// <summary>
    /// One measured check: the name of its answer, whether it ran out of the budget, the nodes all its solves visited, its
    /// largest single solve and its solves. PeakPar solves once per bay count it tries, and the fail cause once per entry
    /// it checks; a default budget limits each solve (<see cref="LotBench.DefaultBudgetFor"/>).
    /// </summary>
    public sealed record BenchSample(LevelId Level, BenchCheck Check, string Answer, bool RanOut, NodeCount Nodes, NodeCount LargestSolve, int Solves);

    /// <summary>
    /// The bench (P9, TC16): builds the bench pack (<see cref="LotBenchPlan"/>), finds its fail positions with the bots, and
    /// measures every check with a budget far above the defaults, so each runs to its answer. Node counts are the same on
    /// every machine; the caller times each measurement to get the time per node.
    /// </summary>
    public static class LotBench
    {
        /// <summary>The budget the bench measures with (TC24's size), far above every default.</summary>
        public static NodeBudget MeasureBudget { get; } = new(20_000_000);

        /// <summary>
        /// The bots whose first failed run on each level is a fail position, the three that stand for players (Q40, Q83): the
        /// reference bot, the slip-prone novice and the greedy habit.
        /// </summary>
        public static ReadOnlyArray<BotProfile> FailingProfiles { get; } = ReadOnlyArray.Of(LotBots.Planner3, LotBots.Planner1, LotBots.Greedy);

        /// <summary>The checks in the order the bench reports them.</summary>
        public static ReadOnlyArray<BenchCheck> Checks { get; } = ReadOnlyArray.Of(
            BenchCheck.PeakPar, BenchCheck.Grade, BenchCheck.Uniqueness, BenchCheck.NearMiss, BenchCheck.RewindReach, BenchCheck.FailCause);

        /// <summary>Slots 0 to <paramref name="count"/> - 1 of the bench pack, each built alone from the bench plan.</summary>
        public static BenchBuild Build(int count)
        {
            if (count < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(count), count, "A slot count is never negative.");
            }

            var levels = new List<BenchLevel>();
            var rejected = new List<BenchReject>();
            for (int index = 0; index < count; index++)
            {
                var slot = new LevelIndex(index);
                LevelId id = LevelId.For(LotBenchPlan.Pack, slot).TryGet(out LevelId levelId)
                    ? levelId
                    : throw new InvalidOperationException("The bench pack id leaves no room for slot " + slot.ToString() + ".");
                switch (LotPackBuilder.Build(LotBenchPlan.Pack, slot, LotBenchPlan.For(slot), LotBenchPlan.CoversFor(slot), NoveltyWindow.Empty))
                {
                    case BuildResult.Built built:
                        levels.Add(new BenchLevel(slot, id, built.Level));
                        break;
                    case BuildResult.Rejected failed:
                        rejected.Add(new BenchReject(slot, failed.Reason));
                        break;
                    default:
                        throw new InvalidOperationException("BuildResult is a closed set.");
                }
            }

            return new BenchBuild(count, ReadOnlyArray.CopyOf(levels), ReadOnlyArray.CopyOf(rejected));
        }

        /// <summary>
        /// The fail positions of the levels: each failing profile's first failed run on each level, of the 200 runs sim
        /// plays (the same Bot streams and move cap), in level order and then profile order. A level a profile never
        /// fails gives it none.
        /// </summary>
        public static ReadOnlyArray<BenchFail> FailsOf(IReadOnlyList<BenchLevel> levels) =>
            ReadOnlyArray.CopyOf(levels.SelectMany(level => FailingProfiles.SelectMany(profile => FirstFail(level, profile))));

        /// <summary>The generator's PeakPar solve of each level: one solve per bay count, from 3 up, until one wins.</summary>
        public static ReadOnlyArray<BenchSample> PeakParSamples(IReadOnlyList<BenchLevel> levels) =>
            ReadOnlyArray.CopyOf(levels.Select(PeakParOf));

        /// <summary>The coverer's grade of each covered level, at the level start.</summary>
        public static ReadOnlyArray<BenchSample> GradeSamples(IReadOnlyList<BenchLevel> levels) =>
            ReadOnlyArray.CopyOf(levels.Where(IsCovered).Select(level =>
            {
                Measured<DeductionGrade> grade = new LotClues(level.Built.Level).GradeMeasured(MeasureBudget);
                return Single(level.Id, BenchCheck.Grade, NameOf(grade.Result), grade.Result is DeductionGrade.BudgetExceeded, grade.Nodes);
            }));

        /// <summary>The coverer's uniqueness check of each covered level: one search node per consistency check.</summary>
        public static ReadOnlyArray<BenchSample> UniquenessSamples(IReadOnlyList<BenchLevel> levels) =>
            ReadOnlyArray.CopyOf(levels.Where(IsCovered).Select(level =>
            {
                var model = new CountingClueModel(new LotClues(level.Built.Level));
                Uniqueness answer = UniquenessCheck.Run(model, MeasureBudget);
                return Single(level.Id, BenchCheck.Uniqueness, NameOf(answer), answer is Uniqueness.BudgetExceeded, new NodeCount(model.Checks));
            }));

        /// <summary>The fail screen's near miss at each fail position.</summary>
        public static ReadOnlyArray<BenchSample> NearMissSamples(IReadOnlyList<BenchFail> fails) =>
            ReadOnlyArray.CopyOf(fails.Select(fail =>
            {
                var solver = new MeasuringPositionSolver(fail.Level.Built.Level);
                NearMiss answer = FailAnalysis.NearMissOf(fail.Attempt, solver, MeasureBudget);
                return solver.SampleOf(fail.Level.Id, BenchCheck.NearMiss, SimNames.Of(answer), answer is NearMiss.Unknown);
            }));

        /// <summary>The fail screen's rewind reach at each fail position.</summary>
        public static ReadOnlyArray<BenchSample> RewindReachSamples(IReadOnlyList<BenchFail> fails) =>
            ReadOnlyArray.CopyOf(fails.Select(fail =>
            {
                var solver = new MeasuringPositionSolver(fail.Level.Built.Level);
                RewindReach answer = FailAnalysis.RewindReachOf(fail.Attempt, solver, MeasureBudget);
                return solver.SampleOf(fail.Level.Id, BenchCheck.RewindReach, NameOf(answer), answer == RewindReach.Unknown);
            }));

        /// <summary>The fail cause at each fail position: one solve per entry its binary search checks.</summary>
        public static ReadOnlyArray<BenchSample> FailCauseSamples(IReadOnlyList<BenchFail> fails) =>
            ReadOnlyArray.CopyOf(fails.Select(fail =>
            {
                LotLevel level = fail.Level.Built.Level;
                var solver = new MeasuringPositionSolver(level);
                FailCause answer = FailAnalysis.CauseOf(fail.Attempt, solver, new LotHiddenMoveCheck(level), MeasureBudget);
                return solver.SampleOf(fail.Level.Id, BenchCheck.FailCause, SimNames.Of(answer), answer is FailCause.Unknown);
            }));

        /// <summary>The default budget that limits each solve of the check: what the engineering gate holds its p99 to.</summary>
        public static NodeBudget DefaultBudgetFor(BenchCheck check) => check switch
        {
            BenchCheck.PeakPar => LotBudgets.PeakPar,
            BenchCheck.Grade => LotBudgets.Clues,
            BenchCheck.Uniqueness => LotBudgets.Clues,
            BenchCheck.NearMiss => LotBudgets.NearMiss,
            BenchCheck.RewindReach => LotBudgets.RewindReach,
            BenchCheck.FailCause => LotBudgets.FailCausePerEntry,
            _ => throw new ArgumentOutOfRangeException(nameof(check), check, "Unknown bench check."),
        };

        /// <summary>The fixed name the bench prints and writes for a check.</summary>
        public static string NameOf(BenchCheck check) => check switch
        {
            BenchCheck.PeakPar => "peakPar",
            BenchCheck.Grade => "grade",
            BenchCheck.Uniqueness => "uniqueness",
            BenchCheck.NearMiss => "nearMiss",
            BenchCheck.RewindReach => "rewindReach",
            BenchCheck.FailCause => "failCause",
            _ => throw new ArgumentOutOfRangeException(nameof(check), check, "Unknown bench check."),
        };

        private static bool IsCovered(BenchLevel level) => level.Built.Level.CoveredAtStartMask != 0;

        private static IEnumerable<BenchFail> FirstFail(BenchLevel level, BotProfile profile)
        {
            LotLevel lot = level.Built.Level;
            for (int run = 0; run < LotSim.RunsPerProfile; run++)
            {
                // A policy keeps what it has read and guessed during its run, so every run gets a new one, as in sim.
                LotBotPolicy policy = LotBots.PolicyFor(profile, level.Built);
                BotRun<LotState, Exit, ExitRejection> played = BotRunner.Run(
                    new JamRules(lot), LotState.Start(lot), profile, policy, BotStreams.For(LotBenchPlan.Pack, level.Slot, profile, run), LotBots.MoveCapFor(lot));
                if (played.Attempt.Outcome is Outcome.Failed)
                {
                    yield return new BenchFail(level, profile, run, played.Attempt, ReadOnlyArray.CopyOf(played.Steps.Select(step => step.Move)));
                    yield break;
                }
            }
        }

        private static BenchSample PeakParOf(BenchLevel level)
        {
            LotLevel lot = level.Built.Level;
            int nodes = 0;
            int largest = 0;
            int solves = 0;
            for (int bays = LotSolver.SetSize; bays <= lot.Bays.Value; bays++)
            {
                Measured<SolveResult<Exit>> tried = LotSolver.SolveMeasured(lot, new CapacityCount(bays), MeasureBudget);
                nodes += tried.Nodes.Value;
                largest = Math.Max(largest, tried.Nodes.Value);
                solves++;
                if (!(tried.Result is SolveResult<Exit>.Unsolvable))
                {
                    string answer = tried.Result is SolveResult<Exit>.Solved ? "Found" : "BudgetExceeded";
                    return new BenchSample(level.Id, BenchCheck.PeakPar, answer, tried.Result is SolveResult<Exit>.BudgetExceeded, new NodeCount(nodes), new NodeCount(largest), solves);
                }
            }

            return new BenchSample(level.Id, BenchCheck.PeakPar, "Unsolvable", false, new NodeCount(nodes), new NodeCount(largest), solves);
        }

        private static BenchSample Single(LevelId level, BenchCheck check, string answer, bool ranOut, NodeCount nodes) =>
            new(level, check, answer, ranOut, nodes, nodes, 1);

        private static string NameOf(DeductionGrade grade) => grade switch
        {
            DeductionGrade.Graded => "Graded",
            DeductionGrade.NeedsGuess => "NeedsGuess",
            DeductionGrade.BudgetExceeded => "BudgetExceeded",
            _ => throw new ArgumentOutOfRangeException(nameof(grade), "Unknown deduction grade."),
        };

        private static string NameOf(Uniqueness answer) => answer switch
        {
            Uniqueness.Unique => "Unique",
            Uniqueness.Multiple => "Multiple",
            Uniqueness.Contradiction => "Contradiction",
            Uniqueness.BudgetExceeded => "BudgetExceeded",
            _ => throw new ArgumentOutOfRangeException(nameof(answer), "Unknown uniqueness answer."),
        };

        private static string NameOf(RewindReach answer) => answer switch
        {
            RewindReach.Winnable => "Winnable",
            RewindReach.NotWinnable => "NotWinnable",
            RewindReach.Unknown => "Unknown",
            _ => throw new ArgumentOutOfRangeException(nameof(answer), answer, "Unknown rewind reach."),
        };

        /// <summary>Covered Lot's position solver, counting the nodes and the solves of every call it answers.</summary>
        private sealed class MeasuringPositionSolver : IPositionSolver<LotState, Exit>
        {
            private readonly LotLevel _level;
            private int _nodes;
            private int _largest;
            private int _solves;

            public MeasuringPositionSolver(LotLevel level) => _level = level;

            public SolveResult<Exit> SolveFrom(in LotState state, NodeBudget budget)
            {
                Measured<SolveResult<Exit>> measured = LotSolver.SolveFromMeasured(_level, state, budget);
                _nodes += measured.Nodes.Value;
                _largest = Math.Max(_largest, measured.Nodes.Value);
                _solves++;
                return measured.Result;
            }

            public BenchSample SampleOf(LevelId level, BenchCheck check, string answer, bool ranOut) =>
                new(level, check, answer, ranOut, new NodeCount(_nodes), new NodeCount(_largest), _solves);
        }

        /// <summary>A clue model that counts its consistency checks: the uniqueness search makes exactly one per node.</summary>
        private sealed class CountingClueModel : IClueModel
        {
            private readonly IClueModel _inner;

            public CountingClueModel(IClueModel inner) => _inner = inner;

            public int Checks { get; private set; }

            public ReadOnlyArray<HiddenCell> HiddenCells => _inner.HiddenCells;

            public void AppendCandidates(int position, List<ColourId> into) => _inner.AppendCandidates(position, into);

            public bool IsConsistent(PartialAssignment assignment)
            {
                Checks++;
                return _inner.IsConsistent(assignment);
            }
        }
    }
}
