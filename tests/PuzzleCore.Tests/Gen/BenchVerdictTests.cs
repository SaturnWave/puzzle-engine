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
    /// its budgeted solves, the fail screen is judged on its timed p95 and worst case, the gate run on its 1,000 levels and the
    /// greybox pack's estimated build time, and a run without the gate's evidence is not judged at all. Every reason names the
    /// criterion it is about.
    /// </summary>
    public sealed class BenchVerdictTests
    {
        private static readonly LevelId Level = LevelId.Parse("bench-jam-0000").Or(default);

        private static readonly PackId Campaign = PackId.Parse("campaign-jam").Or(default);

        private static readonly long Aim = BenchVerdict.FailScreenAimMs * 1000L;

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

        [Theory]
        [InlineData(BenchAnswer.BudgetExceeded)]
        [InlineData(BenchAnswer.Unknown)]
        public void A_sample_that_ran_out_breaks_the_budget_and_counts_as_over_it(BenchAnswer ranOut)
        {
            List<BenchSample> samples = Samples(Enumerable.Repeat(1, 100));
            samples[0] = samples[0] with { Answer = ranOut };

            Assert.True(samples[0].RanOut);
            Assert.False(BenchVerdict.BudgetHolds(BenchCheck.NearMiss, samples));
            Assert.Equal(1, BenchVerdict.OverBudget(BenchCheck.NearMiss, samples));
        }

        [Fact]
        public void Only_a_budget_that_ran_out_or_an_unknown_answer_is_a_run_out_sample()
        {
            BenchSample sample = Samples(new[] { 1 })[0];

            Assert.Equal(
                new[] { BenchAnswer.BudgetExceeded, BenchAnswer.Unknown },
                Enum.GetValues<BenchAnswer>().Where(answer => (sample with { Answer = answer }).RanOut));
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
            Assert.True(BenchVerdict.ScreenFits(Enumerable.Repeat(Aim * 10, 5).Concat(Enumerable.Repeat(Aim, 95)).ToList()));
            Assert.False(BenchVerdict.ScreenFits(Enumerable.Repeat(Aim + 1, 6).Concat(Enumerable.Repeat(Aim, 94)).ToList()));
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
        public void The_worst_fail_screen_adds_the_slowest_overrun_of_each_budget()
        {
            Assert.Equal(Option.Some(BenchVerdict.PhoneMicroseconds(9 + 7)), BenchVerdict.WorstScreenMicroseconds(new long[] { 3, 9, 5 }, new long[] { 7, 2 }));
            Assert.False(BenchVerdict.WorstScreenMicroseconds(Array.Empty<long>(), new long[] { 7 }).HasValue);
            Assert.False(BenchVerdict.WorstScreenMicroseconds(new long[] { 7 }, Array.Empty<long>()).HasValue);
        }

        [Fact]
        public void A_run_with_the_gates_evidence_and_nothing_wrong_passes()
        {
            Assert.IsType<BenchJudgement.Passed>(BenchVerdict.Judge(Evidence()));
        }

        [Fact]
        public void A_run_at_every_edge_of_the_gate_still_passes()
        {
            // Every fail screen and the worst case take exactly the aim on the phone, or 10 screens in 200 are over it (the p95
            // is still the aim); one sample in 100 is over its check's budget (the p99 is still within it); each budget loses 1%
            // of its own runs; the gate run has exactly its 1,000 levels and 100 covered ones; the greybox pack takes its 60 s.
            BenchEvidence full = Evidence();
            List<BenchSample> oneOver = Samples(Enumerable.Repeat(1, 99).Append(LotBudgets.NearMiss.Nodes + 1));
            BenchEvidence[] atTheEdges =
            {
                full with { ScreenMicroseconds = ReadOnlyArray.CopyOf(Enumerable.Repeat(Aim, 200)), WorstScreenMicroseconds = Option.Some(Aim) },
                full with { ScreenMicroseconds = ReadOnlyArray.CopyOf(Enumerable.Repeat(Aim + 1, 10).Concat(Enumerable.Repeat(Aim, 190))) },
                full with { Checks = ReadOnlyArray.CopyOf(full.Checks.Select(check => check.Check == BenchCheck.NearMiss ? check with { Samples = ReadOnlyArray.CopyOf(oneOver) } : check)) },
                full with { Build = full.Build with { Budgets = new BuildBudgets(300, 3, new ClueChecks(100, 1), 0) } },
                full with { Build = full.Build with { Budgets = new BuildBudgets(100, 1, new ClueChecks(300, 3), 0) } },
                full with { Gate = full.Gate with { Built = BenchVerdict.GateLevels, Covered = BenchVerdict.MinimumSamples } },
                full with { Greybox = Option.Some(new GreyboxEstimate(CoveredTicksPerLevel: 10_000_000, PlainTicksPerLevel: 5_000_000)) },
            };

            Assert.All(atTheEdges, evidence => Assert.IsType<BenchJudgement.Passed>(BenchVerdict.Judge(evidence)));
        }

        [Fact]
        public void Each_piece_of_missing_evidence_leaves_the_gate_not_judged_with_its_own_criterion()
        {
            Assert.All(LackingCases(), row => Assert.Equal(
                new[] { new GateReason(row.Criterion, row.Text) },
                Assert.IsType<BenchJudgement.NotJudged>(BenchVerdict.Judge(row.Evidence)).Reasons));
        }

        [Fact]
        public void Each_kind_of_failure_fails_the_gate_with_its_own_criterion()
        {
            Assert.All(FailingCases(), row => Assert.Equal(
                new[] { new GateReason(row.Criterion, row.Text) },
                Assert.IsType<BenchJudgement.Failed>(BenchVerdict.Judge(row.Evidence)).Reasons));
        }

        [Fact]
        public void Every_criterion_of_the_gate_has_a_case_that_stops_it()
        {
            Assert.Equal(
                Enum.GetValues<GateCriterion>().OrderBy(criterion => criterion),
                LackingCases().Concat(FailingCases()).Select(row => row.Criterion).Distinct().OrderBy(criterion => criterion));
        }

        /// <summary>Evidence that lacks one thing the gate needs, with the one reason that leaves it not judged.</summary>
        private static (BenchEvidence Evidence, GateCriterion Criterion, string Text)[] LackingCases()
        {
            BenchEvidence full = Evidence();
            BenchShape missing = LotBenchPlan.Shapes[0];
            return new (BenchEvidence Evidence, GateCriterion Criterion, string Text)[]
            {
                (full with { Build = full.Build with { Levels = ReadOnlyArray.CopyOf(full.Build.Levels.Where(level => LotBenchPlan.ShapeOf(level.Slot) != missing)) } },
                    GateCriterion.BenchShapes, "1 of the bench plan's shapes have no built level"),
                (full with { Checks = ReadOnlyArray.CopyOf(full.Checks.Where(check => check.Check != BenchCheck.FailCause)) },
                    GateCriterion.CheckPresent, "the bench has no samples of failCause"),
                (full with { Checks = ReadOnlyArray.CopyOf(full.Checks.Select(check => check.Check == BenchCheck.Grade ? check with { Samples = ReadOnlyArray.CopyOf(check.Samples.Take(99)) } : check)) },
                    GateCriterion.CheckSamples, "grade has 99 samples, under 100"),
                (full with { FailPositions = 199, ScreenMicroseconds = ReadOnlyArray.CopyOf(full.ScreenMicroseconds.Take(199)) },
                    GateCriterion.FailPositions, "199 fail positions, under 200"),
                (full with { ScreenMicroseconds = ReadOnlyArray.CopyOf(full.ScreenMicroseconds.Take(199)) },
                    GateCriterion.ScreenTimes, "199 fail screens timed, for 200 fail positions"),
                (full with { ScreenMicroseconds = ReadOnlyArray.CopyOf(full.ScreenMicroseconds.Append(1L)) },
                    GateCriterion.ScreenTimes, "201 fail screens timed, for 200 fail positions"),
                (full with { WorstScreenMicroseconds = Option.None<long>() },
                    GateCriterion.WorstScreenTimed, "no solve ran out of the fail-screen budgets, so their worst case is not timed"),
                (full with { Gate = full.Gate with { Built = BenchVerdict.GateLevels - 1 } },
                    GateCriterion.GateLevels, "the gate run built 999 levels, under 1000"),
                (full with { Gate = full.Gate with { Covered = BenchVerdict.MinimumSamples - 1 } },
                    GateCriterion.GateCovered, "the gate run built 99 covered levels, under 100"),
                (full with { Greybox = Option.None<GreyboxEstimate>() },
                    GateCriterion.GreyboxEstimated, "the gate run built no covered or no plain level, so the greybox pack's build time is not estimated"),
            };
        }

        /// <summary>Evidence with one thing wrong, with the one reason that fails the gate.</summary>
        private static (BenchEvidence Evidence, GateCriterion Criterion, string Text)[] FailingCases()
        {
            BenchEvidence full = Evidence();
            return new (BenchEvidence Evidence, GateCriterion Criterion, string Text)[]
            {
                (full with { Checks = ReadOnlyArray.CopyOf(full.Checks.Select(check => check.Check == BenchCheck.NearMiss ? Timed(check.Check, LotBudgets.NearMiss.Nodes + 1) : check)) },
                    GateCriterion.CheckBudget, "nearMiss's p99 single solve is over its budget, or a solve ran out"),
                (full with { Build = full.Build with { Budgets = full.Build.Budgets with { PeakParOverruns = 2 } } },
                    GateCriterion.PeakParOverruns, "over 1% of the generator's PeakPar solves at the caps ran out of the budget"),
                (full with { Build = full.Build with { Budgets = full.Build.Budgets with { Clues = new ClueChecks(100, 2) } } },
                    GateCriterion.ClueOverruns, "over 1% of the coverer's checks at the caps ran out of the budget"),
                (full with { Build = full.Build with { Budgets = full.Build.Budgets with { GeneratorFaults = 1 } } },
                    GateCriterion.GeneratorFaults, "the generator faulted at the caps: 1 tries its loader refused or its witness lost"),
                (full with { ScreenMicroseconds = ReadOnlyArray.CopyOf(Enumerable.Repeat(Aim + 1, 200)) },
                    GateCriterion.ScreenP95, "the fail screen's p95 on the phone is over 250 ms"),
                (full with { WorstScreenMicroseconds = Option.Some(Aim + 1) },
                    GateCriterion.WorstScreen, "a fail screen whose two solves both run out takes over 250 ms on the phone"),
                (full with { RewindFallbackCases = 1 },
                    GateCriterion.RewindFallback, "rewind reach needs the fallback at 1 of the fail positions"),
                (full with { Gate = full.Gate with { Multiple = 1 } },
                    GateCriterion.GateFaults, "the gate run found faults in campaign-jam"),
                (full with { Greybox = Option.Some(new GreyboxEstimate(CoveredTicksPerLevel: 10_000_001, PlainTicksPerLevel: 5_000_000)) },
                    GateCriterion.GreyboxBuild, "the greybox pack's 40 covered and 40 plain levels would take over 60 s to build"),
            };
        }

        [Fact]
        public void A_run_too_small_for_the_gate_is_not_judged_and_says_everything_it_lacks()
        {
            BenchEvidence full = Evidence();
            BenchEvidence small = full with
            {
                Build = full.Build with { Levels = ReadOnlyArray.CopyOf(full.Build.Levels.Take(1)) },
                Checks = ReadOnlyArray.CopyOf(full.Checks.Select(check => check with { Samples = ReadOnlyArray.CopyOf(check.Samples.Take(99)) })),
                FailPositions = 199,
                ScreenMicroseconds = ReadOnlyArray.CopyOf(full.ScreenMicroseconds.Take(199)),
                WorstScreenMicroseconds = Option.None<long>(),
                Gate = full.Gate with { Built = 999, Covered = 99 },
                Greybox = Option.None<GreyboxEstimate>(),
            };

            var judgement = Assert.IsType<BenchJudgement.NotJudged>(BenchVerdict.Judge(small));

            Assert.Equal(
                new[] { GateCriterion.BenchShapes }
                    .Concat(Enumerable.Repeat(GateCriterion.CheckSamples, LotBench.Checks.Count))
                    .Concat(new[] { GateCriterion.FailPositions, GateCriterion.WorstScreenTimed, GateCriterion.GateLevels, GateCriterion.GateCovered, GateCriterion.GreyboxEstimated }),
                judgement.Reasons.Select(reason => reason.Criterion));
            Assert.StartsWith(Number(LotBenchPlan.Shapes.Count - 1) + " of the bench plan's shapes", judgement.Reasons[0].Text, StringComparison.Ordinal);
        }

        [Fact]
        public void Evidence_with_no_checks_and_no_screen_times_is_not_judged()
        {
            BenchEvidence full = Evidence();

            var judgement = Assert.IsType<BenchJudgement.NotJudged>(BenchVerdict.Judge(
                full with { Checks = ReadOnlyArray.Empty<TimedSamples>(), ScreenMicroseconds = ReadOnlyArray.Empty<long>() }));

            Assert.Equal(
                Enumerable.Repeat(GateCriterion.CheckPresent, LotBench.Checks.Count).Append(GateCriterion.ScreenTimes),
                judgement.Reasons.Select(reason => reason.Criterion));
        }

        [Fact]
        public void A_failure_in_a_small_run_fails_and_still_names_what_the_run_lacked()
        {
            BenchEvidence full = Evidence();

            var judgement = Assert.IsType<BenchJudgement.Failed>(BenchVerdict.Judge(
                full with { RewindFallbackCases = 1, FailPositions = 199, ScreenMicroseconds = ReadOnlyArray.CopyOf(full.ScreenMicroseconds.Take(199)) }));

            Assert.Equal(
                new[] { "rewind reach needs the fallback at 1 of the fail positions", "199 fail positions, under 200" },
                judgement.Reasons.Select(reason => reason.Text));
        }

        /// <summary>
        /// A run that has everything the gate names: every shape built, 100 samples per check, 200 timed fail positions, a
        /// timed overrun, a gate run of 1,000 levels with 190 covered, and a greybox estimate of 40 × 10 ms + 40 × 2 ms.
        /// </summary>
        private static BenchEvidence Evidence()
        {
            BuiltLevel built = Assert.IsType<BuildResult.Built>(LotGateRun.Build(Campaign, Plans.Golden, 1)[0].Result).Level;
            IEnumerable<BenchLevel> levels = Enumerable.Range(0, LotBenchPlan.CycleSlots).Select(slot => new BenchLevel(new LevelIndex(slot), Level, built));
            var build = new BenchBuild(LotBenchPlan.CycleSlots, ReadOnlyArray.CopyOf(levels), ReadOnlyArray.Empty<BenchReject>(), new BuildBudgets(100, 1, new ClueChecks(100, 1), 0));
            ReadOnlyArray<TimedSamples> checks = ReadOnlyArray.CopyOf(LotBench.Checks.Select(check => Timed(check, 1)));
            var gate = new GateRun(Campaign, 1010, 1000, 190, 0, 0, 0, 0, 0, 0, new BuildBudgets(1000, 0, ClueChecks.None, 0));
            var greybox = new GreyboxEstimate(CoveredTicksPerLevel: 100_000, PlainTicksPerLevel: 20_000);
            return new BenchEvidence(build, checks, 200, ReadOnlyArray.CopyOf(Enumerable.Repeat(1L, 200)), Option.Some(1L), 0, gate, Option.Some(greybox));
        }

        private static TimedSamples Timed(BenchCheck check, int nodes) =>
            new(check, ReadOnlyArray.CopyOf(Enumerable.Repeat(nodes, 100).Select(count =>
                new BenchSample(Level, check, BenchAnswer.No, new NodeCount(count), new NodeCount(count), 1, Option.None<BenchRun>()))), Option.Some(1L));

        private static List<BenchSample> Samples(IEnumerable<int> nodes) =>
            nodes.Select(count => new BenchSample(Level, BenchCheck.NearMiss, BenchAnswer.No, new NodeCount(count), new NodeCount(count), 1, Option.None<BenchRun>())).ToList();

        private static string Number(int value) => value.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }
}
