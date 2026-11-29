using System;
using System.Collections.Generic;
using System.Linq;

namespace PuzzleCore.Gen
{
    /// <summary>A check's samples with this machine's time per node, in picoseconds (0 when the check visited no node).</summary>
    public sealed record TimedSamples(BenchCheck Check, ReadOnlyArray<BenchSample> Samples, long PicosecondsPerNode)
    {
        /// <summary>The time per node of samples that took <paramref name="elapsedTicks"/> (100 ns each) to measure.</summary>
        public static TimedSamples Of(BenchCheck check, ReadOnlyArray<BenchSample> samples, long elapsedTicks)
        {
            long nodes = samples.Sum(sample => (long)sample.Nodes.Value);
            return new TimedSamples(check, samples, nodes == 0 ? 0 : elapsedTicks * 100_000 / nodes);
        }
    }

    /// <summary>
    /// The bench's judgement of its measurements (P9): the engineering gate's timed checks hold when the p99 of every check's
    /// largest single solve is within its default budget and nothing ran out; the fail screen fits Q45 when its p95 answer
    /// time, on a phone <see cref="PhoneSlowdown"/> times slower than this machine, is within <see cref="FailScreenAimMs"/>;
    /// the gate passes when both hold and the 1,000-level run found nothing.
    /// </summary>
    public static class BenchVerdict
    {
        /// <summary>How much slower the mid-range reference phone (Q45) is assumed to be than the PC; P13 measures it.</summary>
        public const int PhoneSlowdown = 10;

        /// <summary>Q45's aim: the fail screen answers within 250 ms for 95% of fails.</summary>
        public const int FailScreenAimMs = 250;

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

        /// <summary>
        /// Each fail position's fail screen answer time on the phone, in microseconds, sorted ascending: its near miss and
        /// rewind reach, with the fail cause when given, each at its check's time per node, times the slowdown. The samples
        /// must come from the same fail positions in the same order.
        /// </summary>
        public static IReadOnlyList<long> PhoneMicroseconds(TimedSamples nearMiss, TimedSamples rewindReach, Option<TimedSamples> failCause, int slowdown)
        {
            var parts = new List<TimedSamples> { nearMiss, rewindReach };
            if (failCause.TryGet(out TimedSamples? cause))
            {
                parts.Add(cause);
            }

            if (parts.Any(part => part.Samples.Count != nearMiss.Samples.Count))
            {
                throw new ArgumentException("The fail checks must hold the same fail positions.", nameof(rewindReach));
            }

            return Enumerable.Range(0, nearMiss.Samples.Count)
                .Select(index => parts.Sum(part => part.Samples[index].Nodes.Value * part.PicosecondsPerNode) * slowdown / 1_000_000)
                .OrderBy(microseconds => microseconds)
                .ToList();
        }

        /// <summary>The fail screen fits Q45 when its p95 on the phone is within the aim; with no fail positions there is nothing to miss it.</summary>
        public static bool ScreenFits(IReadOnlyList<long> phoneMicroseconds) =>
            phoneMicroseconds.Count == 0 || NodePercentiles.NearestRank(phoneMicroseconds, 950) <= FailScreenAimMs * 1000L;

        /// <summary>The engineering gate: every check's budget holds, the fail screen fits and the 1,000-level run found nothing.</summary>
        public static bool Passed(IReadOnlyList<TimedSamples> checks, bool screenFits, GateRun gate) =>
            checks.All(check => BudgetHolds(check.Check, check.Samples)) && screenFits && gate.Passed;
    }
}
