using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace PuzzleCore.Gen
{
    /// <summary>A check's samples with this machine's time per node in picoseconds, when the check visited any node.</summary>
    public sealed record TimedSamples(BenchCheck Check, ReadOnlyArray<BenchSample> Samples, Option<long> PicosecondsPerNode)
    {
        /// <summary>The time per node of samples that took <paramref name="elapsedTicks"/> (100 ns each) to measure.</summary>
        public static TimedSamples Of(BenchCheck check, ReadOnlyArray<BenchSample> samples, long elapsedTicks)
        {
            long nodes = samples.Sum(sample => (long)sample.Nodes.Value);
            return new TimedSamples(check, samples, nodes == 0 ? Option.None<long>() : Option.Some(elapsedTicks * 100_000 / nodes));
        }
    }

    /// <summary>
    /// Everything the engineering gate is judged on: the bench pack's build, every check's samples, the fail positions, the
    /// fail screen's answer time on the phone for each of them, the time of a fail screen whose two solves both run out
    /// (none when no solve ran out of the budget), the positions that would need the rewind fallback, and the 1,000-level
    /// run.
    /// </summary>
    public sealed record BenchEvidence(
        BenchBuild Build,
        ReadOnlyArray<TimedSamples> Checks,
        int FailPositions,
        ReadOnlyArray<long> ScreenMicroseconds,
        Option<long> WorstScreenMicroseconds,
        int RewindFallbackCases,
        GateRun Gate);

    /// <summary>The engineering gate's verdict. Closed set.</summary>
    public abstract record BenchJudgement
    {
        private BenchJudgement()
        {
        }

        public sealed record Passed : BenchJudgement;

        /// <summary>A check failed; the reasons name each one, then any reason the run was too small.</summary>
        public sealed record Failed(ReadOnlyArray<string> Reasons) : BenchJudgement;

        /// <summary>Nothing failed, but the run was too small to judge the gate: the reasons say what it lacked.</summary>
        public sealed record NotJudged(ReadOnlyArray<string> Reasons) : BenchJudgement;
    }

    /// <summary>
    /// The bench's judgement of the engineering gate (P9). It needs the evidence the gate names: every shape of the bench
    /// plan built, at least <see cref="MinimumSamples"/> samples of each check, <see cref="MinimumFailPositions"/> fail
    /// positions, an overrun to time and a run of <see cref="GateSlots"/> campaign slots. It then passes when every check's
    /// p99 single solve is within its default budget with nothing run out, at most 1% of the builder's budgeted solves ran
    /// out at the caps, the fail screen's p95 and its worst case on a phone <see cref="PhoneSlowdown"/> times slower are
    /// within <see cref="FailScreenAimMs"/>, no position needs the rewind fallback, and the 1,000-level run found nothing.
    /// </summary>
    public static class BenchVerdict
    {
        /// <summary>How much slower the mid-range reference phone (Q45) is assumed to be than the PC; P13 measures it.</summary>
        public const int PhoneSlowdown = 10;

        /// <summary>Q45's aim: the fail screen answers within 250 ms for 95% of fails.</summary>
        public const int FailScreenAimMs = 250;

        /// <summary>The fewest samples a check's p99 is judged on.</summary>
        public const int MinimumSamples = 100;

        /// <summary>The fewest fail positions: P13's timing log replays at least 200 fail screens.</summary>
        public const int MinimumFailPositions = 200;

        /// <summary>The engineering gate's run: a 1,000-level generated pack, counted in slots.</summary>
        public const int GateSlots = 1000;

        /// <summary>The samples that ran out or whose largest solve is over the check's default budget.</summary>
        public static int OverBudget(BenchCheck check, IEnumerable<BenchSample> samples)
        {
            int budget = LotBench.DefaultBudgetFor(check).Nodes;
            return samples.Count(sample => sample.RanOut || sample.LargestSolve.Value > budget);
        }

        /// <summary>Nothing ran out, and the p99 of the largest single solve is within the default budget (true for no samples).</summary>
        public static bool BudgetHolds(BenchCheck check, IReadOnlyCollection<BenchSample> samples) =>
            !samples.Any(sample => sample.RanOut)
            && (!NodePercentiles.Of(samples.Select(sample => sample.LargestSolve)).TryGet(out NodePercentiles? largest)
                || largest.P99.Value <= LotBench.DefaultBudgetFor(check).Nodes);

        /// <summary>Phone microseconds of a time measured in ticks of 100 ns on the PC.</summary>
        public static long PhoneMicroseconds(long ticks) => ticks * PhoneSlowdown / 10;

        /// <summary>The fail screen fits Q45 when its p95 on the phone is within the aim (true for no fail positions).</summary>
        public static bool ScreenFits(IReadOnlyList<long> phoneMicroseconds) =>
            phoneMicroseconds.Count == 0 || NodePercentiles.NearestRank(Sorted(phoneMicroseconds), 950) <= FailScreenAimMs * 1000L;

        /// <summary>At most 1% of <paramref name="runs"/> ran out: the p99 finished within the budget (true for none run).</summary>
        public static bool WithinP99(int overruns, int runs) => overruns * 100L <= runs;

        public static BenchJudgement Judge(BenchEvidence evidence)
        {
            var failed = new List<string>();
            var lacking = new List<string>();
            JudgeTheBuild(evidence.Build, failed, lacking);
            foreach (TimedSamples check in evidence.Checks)
            {
                string name = LotBench.NameOf(check.Check);
                if (check.Samples.Count < MinimumSamples)
                {
                    lacking.Add(name + " has " + Number(check.Samples.Count) + " samples, under " + Number(MinimumSamples));
                }

                if (!BudgetHolds(check.Check, check.Samples))
                {
                    failed.Add(name + "'s p99 single solve is over its budget, or a solve ran out");
                }
            }

            if (evidence.FailPositions < MinimumFailPositions)
            {
                lacking.Add(Number(evidence.FailPositions) + " fail positions, under " + Number(MinimumFailPositions));
            }

            if (!ScreenFits(evidence.ScreenMicroseconds))
            {
                failed.Add("the fail screen's p95 on the phone is over " + Number(FailScreenAimMs) + " ms");
            }

            if (!evidence.WorstScreenMicroseconds.TryGet(out long worst))
            {
                lacking.Add("no solve ran out of the fail-screen budgets, so their worst case is not timed");
            }
            else if (worst > FailScreenAimMs * 1000L)
            {
                failed.Add("a fail screen whose two solves both run out takes over " + Number(FailScreenAimMs) + " ms on the phone");
            }

            if (evidence.RewindFallbackCases > 0)
            {
                failed.Add("rewind reach needs the fallback at " + Number(evidence.RewindFallbackCases) + " of the fail positions");
            }

            JudgeTheRun(evidence.Gate, failed, lacking);
            if (failed.Count > 0)
            {
                return new BenchJudgement.Failed(ReadOnlyArray.CopyOf(failed.Concat(lacking)));
            }

            return lacking.Count > 0 ? new BenchJudgement.NotJudged(ReadOnlyArray.CopyOf(lacking)) : new BenchJudgement.Passed();
        }

        private static void JudgeTheBuild(BenchBuild build, List<string> failed, List<string> lacking)
        {
            if (!build.MissingShapes.IsEmpty)
            {
                lacking.Add(Number(build.MissingShapes.Count) + " of the bench plan's shapes have no built level");
            }

            if (!WithinP99(build.Budgets.PeakParOverruns, build.Budgets.PeakParSolves))
            {
                failed.Add("over 1% of the generator's PeakPar solves at the caps ran out of the budget");
            }

            if (!WithinP99(build.Budgets.Clues.Overruns, build.Budgets.Clues.Checks))
            {
                failed.Add("over 1% of the coverer's checks at the caps ran out of the budget");
            }

            if (build.Budgets.GeneratorFaults > 0)
            {
                failed.Add("the generator faulted at the caps: " + Number(build.Budgets.GeneratorFaults) + " tries its loader refused or its witness lost");
            }
        }

        private static void JudgeTheRun(GateRun gate, List<string> failed, List<string> lacking)
        {
            if (gate.Slots < GateSlots)
            {
                lacking.Add("the gate run has " + Number(gate.Slots) + " slots, under " + Number(GateSlots));
            }

            if (!gate.Passed)
            {
                failed.Add("the gate run found faults in " + gate.Pack.Value);
            }
        }

        private static List<long> Sorted(IEnumerable<long> values) => values.OrderBy(value => value).ToList();

        private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);
    }
}
