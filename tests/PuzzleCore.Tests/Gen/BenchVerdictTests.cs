using System;
using System.Collections.Generic;
using System.Linq;
using PuzzleCore.Gen;
using PuzzleCore.Jam;
using PuzzleCore.Randomness;
using PuzzleCore.Records;
using PuzzleCore.Tests.Support;
using Xunit;

namespace PuzzleCore.Tests.Gen
{
    /// <summary>
    /// The bench's judgement (P9): a check's budget holds on the p99 of its largest solve, the builder may lose at most 1% of
    /// its budgeted solves, the fail screen is judged on its timed p95 and worst case, and a run too small for the gate is
    /// not judged at all.
    /// </summary>
    public sealed class BenchVerdictTests
    {
        private static readonly LevelId Level = LevelId.Parse("bench-jam-0000").Or(default);

        private static readonly PackId Campaign = PackId.Parse("campaign-jam").Or(default);

        [Fact]
        public void A_budget_holds_while_the_p99_of_the_largest_solve_is_within_it()
        {
            int budget = LotBudgets.NearMiss.Nodes;
            List<BenchSample> within = Samples(Enumerable.Repeat(budget, 100));
            List<BenchSample> oneOverOfHundred = Samples(Enumerable.Repeat(1, 99).Append(budget + 1));
            List<BenchSample> twoOverOfHundred = Samples(Enumerable.Repeat(1, 98).Concat(new[] { budget + 1, budget + 1 }));

            Assert.True(BenchVerdict.BudgetHolds(BenchCheck.NearMiss, within));
            Assert.True(BenchVerdict.BudgetHolds(BenchCheck.NearMiss, oneOverOfHundred));
            Assert.False(BenchVerdict.BudgetHolds(BenchCheck.NearMiss, twoOverOfHundred));
            Assert.Equal((0, 1, 2), (
                BenchVerdict.OverBudget(BenchCheck.NearMiss, within),
                BenchVerdict.OverBudget(BenchCheck.NearMiss, oneOverOfHundred),
                BenchVerdict.OverBudget(BenchCheck.NearMiss, twoOverOfHundred)));
        }

        [Fact]
        public void A_sample_that_ran_out_breaks_the_budget_and_counts_as_over_it()
        {
            List<BenchSample> samples = Samples(Enumerable.Repeat(1, 100));
            samples[0] = samples[0] with { Answer = BenchAnswer.Unknown };

            Assert.True(samples[0].RanOut);
            Assert.False(BenchVerdict.BudgetHolds(BenchCheck.NearMiss, samples));
            Assert.Equal(1, BenchVerdict.OverBudget(BenchCheck.NearMiss, samples));
        }

        [Fact]
        public void The_budget_is_judged_on_the_largest_solve_not_on_the_total_of_the_solves()
        {
            // A fail cause of three solves: 18,000 nodes in all, none of them over its 10,000-node budget per entry.
            List<BenchSample> samples = Enumerable.Repeat(
                new BenchSample(Level, BenchCheck.FailCause, BenchAnswer.Capacity, new NodeCount(18_000), new NodeCount(6_000), 3, Option.None<BenchRun>()), 100).ToList();

            Assert.True(BenchVerdict.BudgetHolds(BenchCheck.FailCause, samples));
            Assert.Equal(0, BenchVerdict.OverBudget(BenchCheck.FailCause, samples));
        }

        [Fact]
        public void The_time_per_node_divides_the_measured_time_by_every_node_visited()
        {
            // 2,000 nodes measured in 10 ticks of 100 ns: 1,000 ns, so 500 ps a node. No node visited gives no rate.
            TimedSamples timed = TimedSamples.Of(BenchCheck.PeakPar, ReadOnlyArray.CopyOf(Samples(new[] { 1_500, 500 })), 10);
            TimedSamples none = TimedSamples.Of(BenchCheck.PeakPar, ReadOnlyArray.CopyOf(Samples(new[] { 0 })), 10);

            Assert.Equal(Option.Some(500L), timed.PicosecondsPerNode);
            Assert.False(none.PicosecondsPerNode.HasValue);
        }

        [Fact]
        public void A_time_on_the_pc_is_ten_times_longer_on_the_phone()
        {
            // 12 ticks of 100 ns is 1.2 µs on the PC, so 12 µs on the phone.
            Assert.Equal(12, BenchVerdict.PhoneMicroseconds(12));
        }

        [Fact]
        public void The_screen_fits_while_its_p95_is_within_the_aim_in_any_order()
        {
            long aim = BenchVerdict.FailScreenAimMs * 1000L;

            Assert.True(BenchVerdict.ScreenFits(Enumerable.Repeat(aim * 10, 5).Concat(Enumerable.Repeat(aim, 95)).ToList()));
            Assert.False(BenchVerdict.ScreenFits(Enumerable.Repeat(aim + 1, 6).Concat(Enumerable.Repeat(aim, 94)).ToList()));
            Assert.True(BenchVerdict.ScreenFits(new List<long>()));
        }

        [Fact]
        public void At_most_one_run_in_a_hundred_may_run_out()
        {
            Assert.True(BenchVerdict.WithinP99(0, 0));
            Assert.True(BenchVerdict.WithinP99(1, 100));
            Assert.False(BenchVerdict.WithinP99(2, 100));
        }

        [Fact]
        public void A_run_with_the_gates_evidence_and_nothing_wrong_passes()
        {
            Assert.IsType<BenchJudgement.Passed>(BenchVerdict.Judge(Evidence()));
        }

        [Fact]
        public void A_run_at_every_edge_of_the_gate_still_passes()
        {
            // Every fail screen and the worst case take exactly the aim on the phone, and each budget loses 1% of its own runs.
            BenchEvidence full = Evidence();
            long aim = BenchVerdict.FailScreenAimMs * 1000L;
            BenchEvidence atTheAim = full with
            {
                ScreenMicroseconds = ReadOnlyArray.CopyOf(Enumerable.Repeat(aim, 200)),
                WorstScreenMicroseconds = Option.Some(aim),
            };
            BenchEvidence peakParAtOnePercent = full with { Build = full.Build with { Budgets = new BuildBudgets(300, 3, new ClueChecks(100, 1), 0) } };
            BenchEvidence cluesAtOnePercent = full with { Build = full.Build with { Budgets = new BuildBudgets(100, 1, new ClueChecks(300, 3), 0) } };

            Assert.IsType<BenchJudgement.Passed>(BenchVerdict.Judge(atTheAim));
            Assert.IsType<BenchJudgement.Passed>(BenchVerdict.Judge(peakParAtOnePercent));
            Assert.IsType<BenchJudgement.Passed>(BenchVerdict.Judge(cluesAtOnePercent));
        }

        [Fact]
        public void A_bench_that_misses_one_shape_of_its_plan_is_not_judged()
        {
            BenchEvidence full = Evidence();
            BenchShape missing = LotBenchPlan.Shapes[0];
            BenchEvidence oneShort = full with
            {
                Build = full.Build with { Levels = ReadOnlyArray.CopyOf(full.Build.Levels.Where(level => LotBenchPlan.ShapeOf(level.Slot) != missing)) },
            };

            var judgement = Assert.IsType<BenchJudgement.NotJudged>(BenchVerdict.Judge(oneShort));

            Assert.Equal(new[] { "1 of the bench plan's shapes have no built level" }, judgement.Reasons);
        }

        [Fact]
        public void A_run_too_small_for_the_gate_is_not_judged_and_says_what_it_lacks()
        {
            BenchEvidence full = Evidence();
            BenchEvidence small = full with
            {
                Build = full.Build with { Levels = ReadOnlyArray.CopyOf(full.Build.Levels.Take(1)) },
                Checks = ReadOnlyArray.CopyOf(full.Checks.Select(check => check with { Samples = ReadOnlyArray.CopyOf(check.Samples.Take(99)) })),
                FailPositions = 199,
                WorstScreenMicroseconds = Option.None<long>(),
                Gate = full.Gate with { Slots = 999 },
            };

            var judgement = Assert.IsType<BenchJudgement.NotJudged>(BenchVerdict.Judge(small));
            Assert.Equal(1 + 6 + 1 + 1 + 1, judgement.Reasons.Count);
            Assert.Contains(judgement.Reasons, reason => reason.StartsWith(Number(LotBenchPlan.Shapes.Count - 1) + " of the bench plan's shapes", StringComparison.Ordinal));
            Assert.Contains("199 fail positions, under 200", judgement.Reasons);
            Assert.Contains("the gate run has 999 slots, under 1000", judgement.Reasons);
        }

        [Fact]
        public void Each_kind_of_failure_fails_the_gate_with_its_own_reason()
        {
            BenchEvidence full = Evidence();
            long overAim = (BenchVerdict.FailScreenAimMs * 1000L) + 1;
            BenchEvidence[] broken =
            {
                full with { Checks = ReadOnlyArray.CopyOf(full.Checks.Select((check, index) => index == 3 ? Timed(check.Check, LotBudgets.NearMiss.Nodes + 1) : check)) },
                full with { Build = full.Build with { Budgets = full.Build.Budgets with { PeakParOverruns = 2 } } },
                full with { Build = full.Build with { Budgets = full.Build.Budgets with { Clues = new ClueChecks(100, 2) } } },
                full with { Build = full.Build with { Budgets = full.Build.Budgets with { GeneratorFaults = 1 } } },
                full with { ScreenMicroseconds = ReadOnlyArray.CopyOf(Enumerable.Repeat(overAim, 200)) },
                full with { WorstScreenMicroseconds = Option.Some(overAim) },
                full with { RewindFallbackCases = 1 },
                full with { Gate = full.Gate with { Multiple = 1 } },
            };

            List<ReadOnlyArray<string>> reasons = broken.Select(evidence => Assert.IsType<BenchJudgement.Failed>(BenchVerdict.Judge(evidence)).Reasons).ToList();

            Assert.All(reasons, reason => Assert.Single(reason));
            Assert.Equal(reasons.Count, reasons.Select(reason => reason[0]).Distinct(StringComparer.Ordinal).Count());
        }

        [Fact]
        public void A_failure_in_a_small_run_fails_and_still_names_what_the_run_lacked()
        {
            BenchEvidence full = Evidence();

            var judgement = Assert.IsType<BenchJudgement.Failed>(BenchVerdict.Judge(full with { RewindFallbackCases = 1, FailPositions = 199 }));

            Assert.Equal(new[] { "rewind reach needs the fallback at 1 of the fail positions", "199 fail positions, under 200" }, judgement.Reasons);
        }

        /// <summary>A run that has everything the gate names: every shape built, 100 samples per check, 200 fail positions.</summary>
        private static BenchEvidence Evidence()
        {
            BuiltLevel built = Assert.IsType<BuildResult.Built>(LotGateRun.Build(Campaign, Plans.Golden, 1)[0].Result).Level;
            IEnumerable<BenchLevel> levels = Enumerable.Range(0, LotBenchPlan.CycleSlots).Select(slot => new BenchLevel(new LevelIndex(slot), Level, built));
            var build = new BenchBuild(LotBenchPlan.CycleSlots, ReadOnlyArray.CopyOf(levels), ReadOnlyArray.Empty<BenchReject>(), new BuildBudgets(100, 1, new ClueChecks(100, 1), 0));
            ReadOnlyArray<TimedSamples> checks = ReadOnlyArray.CopyOf(LotBench.Checks.Select(check => Timed(check, 1)));
            var gate = new GateRun(Campaign, 1000, 990, 190, 0, 0, 0, 0, 0, 0, new BuildBudgets(1000, 0, ClueChecks.None, 0));
            return new BenchEvidence(build, checks, 200, ReadOnlyArray.CopyOf(Enumerable.Repeat(1L, 200)), Option.Some(1L), 0, gate);
        }

        private static TimedSamples Timed(BenchCheck check, int nodes) =>
            new(check, ReadOnlyArray.CopyOf(Enumerable.Repeat(nodes, 100).Select(count =>
                new BenchSample(Level, check, BenchAnswer.No, new NodeCount(count), new NodeCount(count), 1, Option.None<BenchRun>()))), Option.Some(1L));

        private static List<BenchSample> Samples(IEnumerable<int> nodes) =>
            nodes.Select(count => new BenchSample(Level, BenchCheck.NearMiss, BenchAnswer.No, new NodeCount(count), new NodeCount(count), 1, Option.None<BenchRun>())).ToList();

        private static string Number(int value) => value.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }
}
