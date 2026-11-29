using System;
using System.Collections.Generic;
using System.Linq;
using PuzzleCore.Gen;
using Xunit;

namespace PuzzleCore.Tests.Gen
{
    /// <summary>The bench's percentiles: nearest rank over the samples, whatever order they come in.</summary>
    public sealed class NodePercentilesTests
    {
        [Fact]
        public void Percentiles_take_the_nearest_rank()
        {
            NodePercentiles hundred = Of(Enumerable.Range(1, 100).Reverse());
            NodePercentiles twoHundred = Of(Enumerable.Range(1, 200));

            Assert.Equal(new NodePercentiles(100, new NodeCount(50), new NodeCount(95), new NodeCount(99), new NodeCount(100)), hundred);
            Assert.Equal(new NodePercentiles(200, new NodeCount(100), new NodeCount(190), new NodeCount(198), new NodeCount(200)), twoHundred);
        }

        [Fact]
        public void A_few_samples_round_their_rank_up()
        {
            // Ranks ceil(0.5 x 3) = 2, ceil(0.95 x 3) = 3 and ceil(0.99 x 3) = 3.
            Assert.Equal(new NodePercentiles(3, new NodeCount(20), new NodeCount(30), new NodeCount(30), new NodeCount(30)), Of(new[] { 30, 10, 20 }));

            // 0.95 x 12 = 11.4: the rank rounds up to 12, not to the nearest 11.
            Assert.Equal(new NodePercentiles(12, new NodeCount(6), new NodeCount(12), new NodeCount(12), new NodeCount(12)), Of(Enumerable.Range(1, 12)));
            Assert.Equal(new NodePercentiles(1, new NodeCount(7), new NodeCount(7), new NodeCount(7), new NodeCount(7)), Of(new[] { 7 }));
        }

        [Fact]
        public void No_samples_give_no_percentiles()
        {
            Assert.False(NodePercentiles.Of(Array.Empty<NodeCount>()).HasValue);
        }

        [Fact]
        public void The_nearest_rank_refuses_no_values_and_a_share_outside_0_to_1000()
        {
            var values = new List<long> { 1, 2, 3 };

            Assert.Equal(1, NodePercentiles.NearestRank(values, 0));
            Assert.Equal(3, NodePercentiles.NearestRank(values, 1000));
            Assert.Throws<ArgumentException>(() => NodePercentiles.NearestRank(new List<long>(), 500));
            Assert.Throws<ArgumentOutOfRangeException>(() => NodePercentiles.NearestRank(values, -1));
            Assert.Throws<ArgumentOutOfRangeException>(() => NodePercentiles.NearestRank(values, 1001));
        }

        private static NodePercentiles Of(IEnumerable<int> values) =>
            NodePercentiles.Of(values.Select(value => new NodeCount(value))).TryGet(out NodePercentiles? found)
                ? found
                : throw new InvalidOperationException("No percentiles.");
    }
}
