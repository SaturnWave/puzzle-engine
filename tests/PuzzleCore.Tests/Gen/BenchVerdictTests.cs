using System;
using System.Collections.Generic;
using System.Linq;
using PuzzleCore.Gen;
using PuzzleCore.Jam;
using PuzzleCore.Randomness;
using PuzzleCore.Records;
using Xunit;

namespace PuzzleCore.Tests.Gen
{
    /// <summary>
    /// The bench's judgement (P9): a check's budget holds on the p99 of its largest solve, the fail screen's phone time adds
    /// up each part at its own time per node, and the gate passes only when everything holds.
    /// </summary>
    public sealed class BenchVerdictTests
    {
        private static readonly LevelId Level = LevelId.Parse("bench-jam-0000").Or(default);

        private static readonly GateRun CleanRun = new(PackId.Parse("campaign-jam").Or(default), 0, 0, 0, 0, 0, 0, 0, 0);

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
            Assert.True(BenchVerdict.BudgetHolds(BenchCheck.NearMiss, new List<BenchSample>()));
            Assert.Equal((0, 1, 2), (
                BenchVerdict.OverBudget(BenchCheck.NearMiss, within),
                BenchVerdict.OverBudget(BenchCheck.NearMiss, oneOverOfHundred),
                BenchVerdict.OverBudget(BenchCheck.NearMiss, twoOverOfHundred)));
        }

        [Fact]
        public void A_sample_that_ran_out_breaks_the_budget_and_counts_as_over_it()
        {
            List<BenchSample> samples = Samples(Enumerable.Repeat(1, 100));
            samples[0] = samples[0] with { RanOut = true };

            Assert.False(BenchVerdict.BudgetHolds(BenchCheck.NearMiss, samples));
            Assert.Equal(1, BenchVerdict.OverBudget(BenchCheck.NearMiss, samples));
        }

        [Fact]
        public void The_budget_is_judged_on_the_largest_solve_not_on_the_total_of_the_solves()
        {
            // A fail cause of three solves: 18,000 nodes in all, none of them over its 10,000-node budget per entry.
            List<BenchSample> samples = Enumerable.Repeat(
                new BenchSample(Level, BenchCheck.FailCause, "Capacity", false, new NodeCount(18_000), new NodeCount(6_000), 3), 100).ToList();

            Assert.True(BenchVerdict.BudgetHolds(BenchCheck.FailCause, samples));
            Assert.Equal(0, BenchVerdict.OverBudget(BenchCheck.FailCause, samples));
        }

        [Fact]
        public void The_time_per_node_divides_the_measured_time_by_every_node_visited()
        {
            // 2,000 nodes measured in 10 ticks of 100 ns: 1,000 ns, so 500 ps a node.
            TimedSamples timed = TimedSamples.Of(BenchCheck.PeakPar, ReadOnlyArray.CopyOf(Samples(new[] { 1_500, 500 })), 10);
            TimedSamples none = TimedSamples.Of(BenchCheck.PeakPar, ReadOnlyArray.CopyOf(Samples(new[] { 0 })), 10);

            Assert.Equal(500, timed.PicosecondsPerNode);
            Assert.Equal(0, none.PicosecondsPerNode);
        }

        [Fact]
        public void The_phone_time_adds_each_part_at_its_own_time_per_node_times_the_slowdown()
        {
            // Fail 0: 1,000 nodes at 2,000 ps + 3,000 at 1,000 ps = 5,000 ns, a thousand times slower 5,000 µs.
            // Fail 1: 10 x 2,000 + 20 x 1,000 ps = 40 ns, so 40 µs. The cause adds 500 x 4,000 ps = 2,000 ns to fail 0.
            var nearMiss = new TimedSamples(BenchCheck.NearMiss, ReadOnlyArray.CopyOf(Samples(new[] { 1_000, 10 })), 2_000);
            var rewindReach = new TimedSamples(BenchCheck.RewindReach, ReadOnlyArray.CopyOf(Samples(new[] { 3_000, 20 })), 1_000);
            var cause = new TimedSamples(BenchCheck.FailCause, ReadOnlyArray.CopyOf(Samples(new[] { 500, 0 })), 4_000);

            IReadOnlyList<long> screen = BenchVerdict.PhoneMicroseconds(nearMiss, rewindReach, Option.None<TimedSamples>(), 1_000);
            IReadOnlyList<long> withCause = BenchVerdict.PhoneMicroseconds(nearMiss, rewindReach, Option.Some(cause), 1_000);

            Assert.Equal(new long[] { 40, 5_000 }, screen);
            Assert.Equal(new long[] { 40, 7_000 }, withCause);
            Assert.Throws<ArgumentException>(() => BenchVerdict.PhoneMicroseconds(
                nearMiss, rewindReach with { Samples = ReadOnlyArray.CopyOf(Samples(new[] { 1 })) }, Option.None<TimedSamples>(), 1));
        }

        [Fact]
        public void The_screen_fits_while_its_p95_is_within_the_aim()
        {
            long aim = BenchVerdict.FailScreenAimMs * 1000L;

            Assert.True(BenchVerdict.ScreenFits(Enumerable.Repeat(aim, 95).Concat(Enumerable.Repeat(aim * 10, 5)).ToList()));
            Assert.False(BenchVerdict.ScreenFits(Enumerable.Repeat(aim, 94).Concat(Enumerable.Repeat(aim + 1, 6)).ToList()));
            Assert.True(BenchVerdict.ScreenFits(new List<long>()));
        }

        [Fact]
        public void The_gate_passes_only_when_every_budget_holds_the_screen_fits_and_the_run_found_nothing()
        {
            var holding = new List<TimedSamples> { new(BenchCheck.NearMiss, ReadOnlyArray.CopyOf(Samples(new[] { 1 })), 0) };
            var breaking = new List<TimedSamples> { new(BenchCheck.NearMiss, ReadOnlyArray.CopyOf(Samples(new[] { LotBudgets.NearMiss.Nodes + 1 })), 0) };

            Assert.True(BenchVerdict.Passed(holding, screenFits: true, CleanRun));
            Assert.False(BenchVerdict.Passed(breaking, screenFits: true, CleanRun));
            Assert.False(BenchVerdict.Passed(holding, screenFits: false, CleanRun));
            Assert.False(BenchVerdict.Passed(holding, screenFits: true, CleanRun with { Multiple = 1 }));
        }

        private static List<BenchSample> Samples(IEnumerable<int> nodes) =>
            nodes.Select(count => new BenchSample(Level, BenchCheck.NearMiss, "No", false, new NodeCount(count), new NodeCount(count), 1)).ToList();
    }
}
