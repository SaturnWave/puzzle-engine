using System;
using System.Collections.Generic;
using System.Linq;

namespace PuzzleCore.Gen
{
    /// <summary>A check's node counts over its samples: p50, p95 and p99 by nearest rank, and the largest.</summary>
    public sealed record NodePercentiles(int Samples, NodeCount P50, NodeCount P95, NodeCount P99, NodeCount Max)
    {
        /// <summary>None for no samples.</summary>
        public static Option<NodePercentiles> Of(IEnumerable<NodeCount> nodes)
        {
            List<long> sorted = nodes.Select(count => (long)count.Value).OrderBy(value => value).ToList();
            if (sorted.Count == 0)
            {
                return Option.None<NodePercentiles>();
            }

            return Option.Some(new NodePercentiles(
                sorted.Count,
                new NodeCount((int)NearestRank(sorted, 500)),
                new NodeCount((int)NearestRank(sorted, 950)),
                new NodeCount((int)NearestRank(sorted, 990)),
                new NodeCount((int)sorted[sorted.Count - 1])));
        }

        /// <summary>
        /// The nearest-rank percentile of values sorted ascending: the smallest value with at least <paramref name="perMille"/>
        /// per mille of the values at or below it.
        /// </summary>
        public static long NearestRank(IReadOnlyList<long> sorted, int perMille)
        {
            if (sorted.Count == 0)
            {
                throw new ArgumentException("A percentile needs at least one value.", nameof(sorted));
            }

            if (perMille < 0 || perMille > 1000)
            {
                throw new ArgumentOutOfRangeException(nameof(perMille), perMille, "A share in per mille runs from 0 to 1000.");
            }

            long rank = ((perMille * (long)sorted.Count) + 999) / 1000;
            return sorted[(int)Math.Max(rank, 1) - 1];
        }
    }
}
