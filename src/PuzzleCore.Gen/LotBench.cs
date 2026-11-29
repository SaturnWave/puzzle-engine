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

    /// <summary>The answer a measured check gave, over every check's own answers. Closed set.</summary>
    public enum BenchAnswer
    {
        Found,
        Unsolvable,
        BudgetExceeded,
        Graded,
        NeedsGuess,
        Unique,
        Multiple,
        Contradiction,
        Yes,
        No,
        SpareUnavailable,
        Unknown,
        Winnable,
        NotWinnable,
        Capacity,
        Deduction,
    }

    /// <summary>A built level of the bench pack.</summary>
    public sealed record BenchLevel(LevelIndex Slot, LevelId Id, BuiltLevel Built);

    /// <summary>A slot of the bench pack the builder rejected, with its reason.</summary>
    public sealed record BenchReject(LevelIndex Slot, BuildFailure Reason);

    /// <summary>
    /// What a pack's budgets cost its builder: the generator's PeakPar solves (one per try that reached it) and those that ran
    /// out, the coverer's grade and uniqueness checks and those that ran out, and the generator's own faults (a try its
    /// loader refused, or a witness that did not win), which the generator's construction rules out.
    /// </summary>
    public sealed record BuildBudgets(int PeakParSolves, int PeakParOverruns, ClueChecks Clues, int GeneratorFaults)
    {
        /// <summary>Counts the failed plain tries and the clue checks of every slot's build.</summary>
        public static BuildBudgets Of(IEnumerable<BuildResult> results)
        {
            int solves = 0;
            int overruns = 0;
            int checks = 0;
            int clueOverruns = 0;
            int faults = 0;
            foreach (BuildResult result in results)
            {
                bool plainBuilt = !(result is BuildResult.Rejected { Reason: BuildFailure.PlainRejected });
                solves += result.FailedPlainTries.Count(ReachedPeakPar) + (plainBuilt ? 1 : 0);
                overruns += result.FailedPlainTries.Count(reason => reason == TryFailure.SolverBudget);
                faults += result.FailedPlainTries.Count(reason => reason is TryFailure.LoaderRejected or TryFailure.WitnessUnsolvable);
                checks += result.ClueChecks.Checks;
                clueOverruns += result.ClueChecks.Overruns;
            }

            return new BuildBudgets(solves, overruns, new ClueChecks(checks, clueOverruns), faults);
        }

        /// <summary>A try that failed at or after the PeakPar solve: the solve ran for it.</summary>
        private static bool ReachedPeakPar(TryFailure reason) =>
            reason is TryFailure.SolverBudget or TryFailure.SlackOutOfBand or TryFailure.WitnessUnsolvable or TryFailure.NotNovel;
    }

    /// <summary>The bench pack as built: its levels and its rejected slots, each in slot order, and what its budgets cost.</summary>
    public sealed record BenchBuild(int Slots, ReadOnlyArray<BenchLevel> Levels, ReadOnlyArray<BenchReject> Rejected, BuildBudgets Budgets)
    {
        /// <summary>The plan's shapes with no built level: a bench this small does not cover the plan.</summary>
        public ReadOnlyArray<BenchShape> MissingShapes =>
            ReadOnlyArray.CopyOf(LotBenchPlan.Shapes.Where(shape => !Levels.Any(level => LotBenchPlan.ShapeOf(level.Slot) == shape)));
    }

    /// <summary>A fail position: a bot's first failed run on a bench level, played to its fail.</summary>
    public sealed record BenchFail(BenchLevel Level, BotProfile Profile, int Run, Attempt<LotState, Exit, ExitRejection> Attempt, ReadOnlyArray<Exit> Moves);

    /// <summary>The bot run a fail position came from.</summary>
    public sealed record BenchRun(BotProfileId Profile, int Run);

    /// <summary>
    /// One measured check: its answer, the nodes all its solves visited, its largest single solve and its solves, and for a
    /// fail position the run it came from. PeakPar solves once per bay count it tries, and the fail cause once per entry it
    /// checks; a default budget limits each single solve (<see cref="LotBench.DefaultBudgetFor"/>).
    /// </summary>
    public sealed record BenchSample(LevelId Level, BenchCheck Check, BenchAnswer Answer, NodeCount Nodes, NodeCount LargestSolve, int Solves, Option<BenchRun> Run)
    {
        /// <summary>The check ran out of its budget before it had an answer.</summary>
        public bool RanOut => Answer is BenchAnswer.BudgetExceeded or BenchAnswer.Unknown;
    }

    /// <summary>A full-level solve below PeakPar that runs out of a fail-screen budget: what a fail screen's overrun costs.</summary>
    public sealed record BenchOverrun(BenchLevel Level, CapacityCount Bays, NodeBudget Budget);

    /// <summary>
    /// The bench (P9, TC16): builds the bench pack (<see cref="LotBenchPlan"/>), finds its fail positions with the bots, and
    /// measures every check with a budget far above the defaults, so each runs to its answer. Node counts are the same on
    /// every machine; the caller times what needs timing.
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
            var results = new List<BuildResult>();
            for (int index = 0; index < count; index++)
            {
                var slot = new LevelIndex(index);
                LevelId id = LevelId.For(LotBenchPlan.Pack, slot).TryGet(out LevelId levelId)
                    ? levelId
                    : throw new InvalidOperationException("The bench pack id leaves no room for slot " + slot.ToString() + ".");
                BuildResult result = LotPackBuilder.Build(LotBenchPlan.Pack, slot, LotBenchPlan.For(slot), LotBenchPlan.CoversFor(slot), NoveltyWindow.Empty);
                results.Add(result);
                switch (result)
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

            return new BenchBuild(count, ReadOnlyArray.CopyOf(levels), ReadOnlyArray.CopyOf(rejected), BuildBudgets.Of(results));
        }

        /// <summary>
        /// The fail positions of the levels: each failing profile's first failed run on each level, of the 200 runs sim
        /// plays (the same Bot streams and move cap), in level order and then profile order. A level a profile never
        /// fails gives it none.
        /// </summary>
        public static ReadOnlyArray<BenchFail> FailsOf(IReadOnlyList<BenchLevel> levels) =>
            ReadOnlyArray.CopyOf(levels.SelectMany(level => FailingProfiles.SelectMany(profile => FirstFail(level, profile))));

        /// <summary>The generator's PeakPar solve of each level, measured by bay count as the generator runs it.</summary>
        public static ReadOnlyArray<BenchSample> PeakParSamples(IReadOnlyList<BenchLevel> levels) =>
            ReadOnlyArray.CopyOf(levels.Select(level =>
            {
                LotLevel lot = level.Built.Level;
                MeasuredPeakPar measured = LotSolver.PeakParMeasured(lot, lot.Bays.AsCapacity, MeasureBudget);
                return new BenchSample(
                    level.Id, BenchCheck.PeakPar, AnswerOf(measured.Result), new NodeCount(measured.Solves.Sum(solve => solve.Value)),
                    new NodeCount(measured.Solves.Max(solve => solve.Value)), measured.Solves.Count, Option.None<BenchRun>());
            }));

        /// <summary>The coverer's grade of each covered level, at the level start.</summary>
        public static ReadOnlyArray<BenchSample> GradeSamples(IReadOnlyList<BenchLevel> levels) =>
            ReadOnlyArray.CopyOf(levels.Where(IsCovered).Select(level =>
            {
                Measured<DeductionGrade> grade = new LotClues(level.Built.Level).GradeMeasured(MeasureBudget);
                return Single(level.Id, BenchCheck.Grade, AnswerOf(grade.Result), grade.Nodes);
            }));

        /// <summary>The coverer's uniqueness check of each covered level: one search node per consistency check.</summary>
        public static ReadOnlyArray<BenchSample> UniquenessSamples(IReadOnlyList<BenchLevel> levels) =>
            ReadOnlyArray.CopyOf(levels.Where(IsCovered).Select(level =>
            {
                var model = new CountingClueModel(new LotClues(level.Built.Level));
                Uniqueness answer = UniquenessCheck.Run(model, MeasureBudget);
                return Single(level.Id, BenchCheck.Uniqueness, AnswerOf(answer), new NodeCount(model.Checks));
            }));

        /// <summary>The fail screen's near miss at each fail position.</summary>
        public static ReadOnlyArray<BenchSample> NearMissSamples(IReadOnlyList<BenchFail> fails) =>
            ReadOnlyArray.CopyOf(fails.Select(fail =>
            {
                var solver = new MeasuringPositionSolver(fail.Level.Built.Level);
                NearMiss answer = FailAnalysis.NearMissOf(fail.Attempt, solver, MeasureBudget);
                return solver.SampleOf(fail, BenchCheck.NearMiss, AnswerOf(answer));
            }));

        /// <summary>The fail screen's rewind reach at each fail position.</summary>
        public static ReadOnlyArray<BenchSample> RewindReachSamples(IReadOnlyList<BenchFail> fails) =>
            ReadOnlyArray.CopyOf(fails.Select(fail =>
            {
                var solver = new MeasuringPositionSolver(fail.Level.Built.Level);
                RewindReach answer = FailAnalysis.RewindReachOf(fail.Attempt, solver, MeasureBudget);
                return solver.SampleOf(fail, BenchCheck.RewindReach, AnswerOf(answer));
            }));

        /// <summary>The fail cause at each fail position: one solve per entry its binary search checks.</summary>
        public static ReadOnlyArray<BenchSample> FailCauseSamples(IReadOnlyList<BenchFail> fails) =>
            ReadOnlyArray.CopyOf(fails.Select(fail =>
            {
                LotLevel level = fail.Level.Built.Level;
                var solver = new MeasuringPositionSolver(level);
                FailCause answer = FailAnalysis.CauseOf(fail.Attempt, solver, new LotHiddenMoveCheck(level), MeasureBudget);
                return solver.SampleOf(fail, BenchCheck.FailCause, AnswerOf(answer));
            }));

        /// <summary>
        /// The fail positions where the rewind fallback would decide something (P9): the one rewind-reach solve runs out of
        /// <paramref name="budget"/>, and a shorter allowed rewind wins within it.
        /// </summary>
        public static int RewindFallbackCases(IReadOnlyList<BenchFail> fails, NodeBudget budget) => fails.Count(fail =>
        {
            var solver = new LotPositionSolver(fail.Level.Built.Level);
            return FailAnalysis.RewindReachOf(fail.Attempt, solver, budget) == RewindReach.Unknown
                && Enumerable.Range(1, Math.Max(fail.Attempt.RewindLimit.Value - 1, 0)).Any(moves =>
                    fail.Attempt.PeekRewind(new MoveCount(moves)).TryGet(out LotState rewound)
                    && solver.SolveFrom(rewound, budget) is SolveResult<Exit>.Solved);
        });

        /// <summary>
        /// For each level, its first full solve below PeakPar, from 3 bays up, that runs out of <paramref name="budget"/>: a
        /// solve that uses the whole fail-screen budget, so its time is what an overrun on the fail screen costs.
        /// </summary>
        public static ReadOnlyArray<BenchOverrun> OverrunsOf(IReadOnlyList<BenchLevel> levels, NodeBudget budget) =>
            ReadOnlyArray.CopyOf(levels.SelectMany(level => Enumerable.Range(LotSolver.SetSize, Math.Max(level.Built.PeakPar.Value - LotSolver.SetSize, 0))
                .Select(bays => new BenchOverrun(level, new CapacityCount(bays), budget))
                .Where(overrun => LotSolver.Solve(overrun.Level.Built.Level, overrun.Bays, budget) is SolveResult<Exit>.BudgetExceeded)
                .Take(1)));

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

        private static BenchSample Single(LevelId level, BenchCheck check, BenchAnswer answer, NodeCount nodes) =>
            new(level, check, answer, nodes, nodes, 1, Option.None<BenchRun>());

        /// <summary>The bench's answer for each kind of result a check gives; a budget that runs out is BudgetExceeded or Unknown.</summary>
        public static BenchAnswer AnswerOf(PeakParResult result) => result switch
        {
            PeakParResult.Found => BenchAnswer.Found,
            PeakParResult.Unsolvable => BenchAnswer.Unsolvable,
            PeakParResult.BudgetExceeded => BenchAnswer.BudgetExceeded,
            _ => throw new ArgumentOutOfRangeException(nameof(result), "Unknown PeakPar result."),
        };

        public static BenchAnswer AnswerOf(DeductionGrade grade) => grade switch
        {
            DeductionGrade.Graded => BenchAnswer.Graded,
            DeductionGrade.NeedsGuess => BenchAnswer.NeedsGuess,
            DeductionGrade.BudgetExceeded => BenchAnswer.BudgetExceeded,
            _ => throw new ArgumentOutOfRangeException(nameof(grade), "Unknown deduction grade."),
        };

        public static BenchAnswer AnswerOf(Uniqueness answer) => answer switch
        {
            Uniqueness.Unique => BenchAnswer.Unique,
            Uniqueness.Multiple => BenchAnswer.Multiple,
            Uniqueness.Contradiction => BenchAnswer.Contradiction,
            Uniqueness.BudgetExceeded => BenchAnswer.BudgetExceeded,
            _ => throw new ArgumentOutOfRangeException(nameof(answer), "Unknown uniqueness answer."),
        };

        public static BenchAnswer AnswerOf(NearMiss answer) => answer switch
        {
            NearMiss.Yes => BenchAnswer.Yes,
            NearMiss.No => BenchAnswer.No,
            NearMiss.SpareUnavailable => BenchAnswer.SpareUnavailable,
            NearMiss.Unknown => BenchAnswer.Unknown,
            _ => throw new ArgumentOutOfRangeException(nameof(answer), "Unknown near miss."),
        };

        public static BenchAnswer AnswerOf(RewindReach answer) => answer switch
        {
            RewindReach.Winnable => BenchAnswer.Winnable,
            RewindReach.NotWinnable => BenchAnswer.NotWinnable,
            RewindReach.Unknown => BenchAnswer.Unknown,
            _ => throw new ArgumentOutOfRangeException(nameof(answer), answer, "Unknown rewind reach."),
        };

        public static BenchAnswer AnswerOf(FailCause answer) => answer switch
        {
            FailCause.Capacity => BenchAnswer.Capacity,
            FailCause.Deduction => BenchAnswer.Deduction,
            FailCause.Unknown => BenchAnswer.Unknown,
            _ => throw new ArgumentOutOfRangeException(nameof(answer), "Unknown fail cause."),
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

            public BenchSample SampleOf(BenchFail fail, BenchCheck check, BenchAnswer answer) =>
                new(fail.Level.Id, check, answer, new NodeCount(_nodes), new NodeCount(_largest), _solves, Option.Some(new BenchRun(fail.Profile.Id, fail.Run)));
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
