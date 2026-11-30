using System;
using PuzzleCore.Gen;
using PuzzleCore.Jam;
using PuzzleCore.Tests.Support;
using Xunit;
using static PuzzleCore.Tests.Support.GreyboxSamples;

namespace PuzzleCore.Tests.Gen
{
    /// <summary>
    /// A couple's pair (Q88): the two candidates closest on their plain twins' Won per mille for Greedy and Planner3 (the
    /// smallest larger gap, then the smallest sum of both gaps, then the earliest slots), in slot order; and a candidate's
    /// covered level and plain twin are what they say.
    /// </summary>
    public sealed class GreyboxCoupleTests
    {
        [Fact]
        public void The_couple_keeps_the_pair_with_the_smallest_larger_gap()
        {
            // 11-12: gaps 5 and 100 (larger 100, though its smaller gap is the smallest); 11-13: 40 and 30 (larger 40);
            // 12-13: 35 and 70 (larger 70).
            var couple = new GreyboxCouple(new[] { Candidate(11, 500, 800), Candidate(12, 505, 900), Candidate(13, 540, 830) }, Array.Empty<RejectedSlot>());

            Assert.Equal((11, 13), (couple.First.Slot.Value, couple.Second.Slot.Value));
            Assert.Equal((40, 30), (couple.GreedyGap.Value, couple.Planner3Gap.Value));
        }

        [Fact]
        public void A_tie_on_the_larger_gap_goes_to_the_smaller_sum_of_both_gaps()
        {
            // Both couples: 11-12 and 11-13 tie on a larger gap of 40, and 12-13 is farther apart. 11-13 has the smaller sum
            // (50 against 70), though in the first couple 11-12 has the smaller Planner3 gap and in the second the smaller
            // Greedy gap.
            var smallerPlanner3Gap = new GreyboxCouple(new[] { Candidate(11, 500, 800), Candidate(12, 540, 830), Candidate(13, 490, 760) }, Array.Empty<RejectedSlot>());
            var smallerGreedyGap = new GreyboxCouple(new[] { Candidate(11, 500, 800), Candidate(12, 530, 840), Candidate(13, 460, 810) }, Array.Empty<RejectedSlot>());

            Assert.Equal((11, 13), (smallerPlanner3Gap.First.Slot.Value, smallerPlanner3Gap.Second.Slot.Value));
            Assert.Equal((11, 13), (smallerGreedyGap.First.Slot.Value, smallerGreedyGap.Second.Slot.Value));
        }

        [Fact]
        public void A_full_tie_goes_to_the_earliest_first_slot_then_the_earliest_second()
        {
            // tied: every pair ties with no gap. laterTie: 12-13, 12-14 and 13-14 tie with no gap, and every pair with 11 is
            // 200 apart on Greedy. crossTie: only 11-14 and 12-13 have no gap.
            var tied = new GreyboxCouple(new[] { Candidate(11, 500, 800), Candidate(12, 500, 800), Candidate(13, 500, 800) }, Array.Empty<RejectedSlot>());
            var laterTie = new GreyboxCouple(
                new[] { Candidate(11, 300, 800), Candidate(12, 500, 800), Candidate(13, 500, 800), Candidate(14, 500, 800) },
                Array.Empty<RejectedSlot>());
            var crossTie = new GreyboxCouple(
                new[] { Candidate(11, 500, 800), Candidate(12, 600, 900), Candidate(13, 600, 900), Candidate(14, 500, 800) },
                Array.Empty<RejectedSlot>());

            Assert.Equal((11, 12), (tied.First.Slot.Value, tied.Second.Slot.Value));
            Assert.Equal((12, 13), (laterTie.First.Slot.Value, laterTie.Second.Slot.Value));
            Assert.Equal((11, 14), (crossTie.First.Slot.Value, crossTie.Second.Slot.Value));
        }

        [Fact]
        public void A_couple_of_two_candidates_keeps_both_however_far_apart()
        {
            var couple = new GreyboxCouple(
                new[] { Candidate(20, 100, 900), Candidate(22, 700, 600) },
                new[] { new RejectedSlot(new LevelIndex(21), new BuildResult.Rejected(BuildFailure.CoverRejected)) });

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

        [Fact]
        public void A_candidate_s_covered_level_has_covers_and_its_twin_none()
        {
            Assert.Throws<ArgumentException>("covered", () => new GreyboxCandidate(
                slot: new LevelIndex(11), covered: Plain, plain: Plain, twinGreedy: new PerMille(500), twinPlanner3: new PerMille(800)));
            Assert.Throws<ArgumentException>("plain", () => new GreyboxCandidate(
                slot: new LevelIndex(11), covered: Covered, plain: Covered, twinGreedy: new PerMille(500), twinPlanner3: new PerMille(800)));
        }
    }
}
