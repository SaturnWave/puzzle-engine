using System;
using PuzzleCore.Gen;
using PuzzleCore.Jam;
using PuzzleCore.Randomness;
using PuzzleCore.Tests.Support;
using Xunit;

namespace PuzzleCore.Tests.Gen
{
    /// <summary>
    /// A couple's pair (Q88): the two candidates closest on their plain twins' Won per mille for Greedy and Planner3 (the
    /// smallest larger gap, then the smallest sum of both gaps, then the earliest slots), in slot order.
    /// </summary>
    public sealed class GreyboxCoupleTests
    {
        private static readonly Lazy<BuiltLevel> AnyLevel = new(() =>
            Assert.IsType<BuildResult.Built>(LotPackBuilder.Build(PackId.Parse("golden-gen").Or(default), new LevelIndex(0), Plans.Golden)).Level);

        [Fact]
        public void The_couple_keeps_the_pair_with_the_smallest_larger_gap()
        {
            // 11-12: gaps 20 and 100 (larger 100); 11-13: 60 and 10 (larger 60); 12-13: 40 and 90 (larger 90).
            var couple = new GreyboxCouple(new[] { Candidate(11, 500, 800), Candidate(12, 520, 900), Candidate(13, 560, 810) }, Array.Empty<RejectedSlot>());

            Assert.Equal((11, 13), (couple.First.Slot.Value, couple.Second.Slot.Value));
            Assert.Equal((60, 10), (couple.GreedyGap.Value, couple.Planner3Gap.Value));
        }

        [Fact]
        public void A_tie_on_the_larger_gap_goes_to_the_smaller_sum_of_both_gaps()
        {
            // 11-12: gaps 40 and 30 (larger 40, sum 70); 11-13: 40 and 0 (larger 40, sum 40); 12-13: 80 and 30.
            var couple = new GreyboxCouple(new[] { Candidate(11, 500, 800), Candidate(12, 540, 830), Candidate(13, 460, 800) }, Array.Empty<RejectedSlot>());

            Assert.Equal((11, 13), (couple.First.Slot.Value, couple.Second.Slot.Value));
        }

        [Fact]
        public void A_full_tie_goes_to_the_earliest_slots()
        {
            // In the second couple, 12-13, 12-14 and 13-14 tie with no gap, and every pair with 11 is 200 apart on Greedy.
            var tied = new GreyboxCouple(new[] { Candidate(11, 500, 800), Candidate(12, 500, 800), Candidate(13, 500, 800) }, Array.Empty<RejectedSlot>());
            var laterTie = new GreyboxCouple(
                new[] { Candidate(11, 300, 800), Candidate(12, 500, 800), Candidate(13, 500, 800), Candidate(14, 500, 800) },
                Array.Empty<RejectedSlot>());

            Assert.Equal((11, 12), (tied.First.Slot.Value, tied.Second.Slot.Value));
            Assert.Equal((12, 13), (laterTie.First.Slot.Value, laterTie.Second.Slot.Value));
        }

        [Fact]
        public void A_couple_of_two_candidates_keeps_both_however_far_apart()
        {
            var couple = new GreyboxCouple(new[] { Candidate(20, 100, 900), Candidate(22, 700, 600) }, new[] { Rejected(21) });

            Assert.Equal((20, 22), (couple.First.Slot.Value, couple.Second.Slot.Value));
            Assert.Equal((600, 300), (couple.GreedyGap.Value, couple.Planner3Gap.Value));
            Assert.Equal(21, Assert.Single(couple.Rejected).Slot.Value);
        }

        [Fact]
        public void A_couple_needs_two_candidates_in_slot_order()
        {
            Assert.Throws<ArgumentException>("candidates", () => new GreyboxCouple(new[] { Candidate(11, 500, 800) }, Array.Empty<RejectedSlot>()));
            Assert.Throws<ArgumentException>("candidates", () => new GreyboxCouple(new[] { Candidate(12, 500, 800), Candidate(11, 500, 800) }, Array.Empty<RejectedSlot>()));
            Assert.Throws<ArgumentException>("candidates", () => new GreyboxCouple(new[] { Candidate(11, 500, 800), Candidate(11, 500, 800) }, Array.Empty<RejectedSlot>()));
        }

        /// <summary>A candidate at the slot with these figures; its levels play no part in the choice.</summary>
        private static GreyboxCandidate Candidate(int slot, int greedy, int planner3) =>
            new(new LevelIndex(slot), AnyLevel.Value, AnyLevel.Value, new PerMille(greedy), new PerMille(planner3));

        private static RejectedSlot Rejected(int slot) =>
            new(new LevelIndex(slot), new BuildResult.Rejected(BuildFailure.CoverRejected));
    }
}
