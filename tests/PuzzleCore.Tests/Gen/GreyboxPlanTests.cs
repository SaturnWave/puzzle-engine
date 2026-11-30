using System;
using System.Globalization;
using System.Linq;
using PuzzleCore.Gen;
using PuzzleCore.Jam;
using PuzzleCore.Packs;
using PuzzleCore.Tests.Support;
using Xunit;

namespace PuzzleCore.Tests.Gen
{
    /// <summary>
    /// The greybox plan (P12, Q88): the committed plan is the campaign's warm-up and its first 40 covered entries after the
    /// warm-up, one couple each, and a content plan of any other shape is refused with the problem that keeps it from
    /// being one.
    /// </summary>
    public sealed class GreyboxPlanTests
    {
        private static readonly LotSlotPlan Plain = Plans.Campaign.For(new LevelIndex(0));

        private static readonly LotSlotPlan Covered = Plans.Campaign.For(new LevelIndex(11));

        [Fact]
        public void The_committed_plan_s_warm_up_is_the_campaign_s_first_eleven_slots()
        {
            LotContentPlan greybox = CommittedGreybox.Plan.Content;

            Assert.Equal(new SlotRun(new LevelIndex(0), 11), GreyboxPlan.WarmUp);
            Assert.All(GreyboxPlan.WarmUp.Slots, slot => Assert.Equal(Plans.Campaign.For(slot), greybox.For(slot)));
        }

        [Fact]
        public void Each_couple_of_the_committed_plan_is_the_next_covered_entry_of_the_campaign_after_the_warm_up()
        {
            LotSlotPlan[] coveredEntries = Enumerable.Range(GreyboxPlan.WarmUpSlots, Plans.CampaignLength - GreyboxPlan.WarmUpSlots)
                .Select(slot => Plans.Campaign.For(new LevelIndex(slot)))
                .Where(entry => entry.Covers.HasValue)
                .Take(40)
                .ToArray();

            Assert.Equal(40, CommittedGreybox.Plan.Couples.Count);
            Assert.Equal(coveredEntries, CommittedGreybox.Plan.Couples.Select(couple => CommittedGreybox.Plan.Content.For(couple.Start)));
        }

        [Fact]
        public void Each_couple_of_the_committed_plan_has_a_slot_for_each_candidate_and_each_slot_the_build_left_out()
        {
            // Q88: three covered candidates per entry. The committed report lists every slot of every couple.
            string[] lines = CommittedGreybox.Text(GreyboxReport.CandidatesFileName(CommittedGreybox.Pack)).Split('\n', StringSplitOptions.RemoveEmptyEntries);
            int[] built = Enumerable.Range(0, 40).Select(couple => lines.Skip(1).Count(line => line.StartsWith(Number(couple) + ",", StringComparison.Ordinal) && line.Contains(",Built,", StringComparison.Ordinal))).ToArray();

            Assert.Equal(3, GreyboxPlan.CandidatesPerCouple);
            Assert.All(built, count => Assert.Equal(GreyboxPlan.CandidatesPerCouple, count));
            Assert.Equal(CommittedGreybox.Plan.Couples.Sum(couple => couple.Count), lines.Length - 1);
        }

        [Fact]
        public void A_slot_run_holds_its_slots_from_start_to_last()
        {
            var run = new SlotRun(new LevelIndex(11), 3);

            Assert.Equal(13, run.Last.Value);
            Assert.Equal(new[] { 11, 12, 13 }, run.Slots.Select(slot => slot.Value));
            Assert.Equal(new[] { false, true, true, true, false }, new[] { 10, 11, 12, 13, 14 }.Select(slot => run.Holds(new LevelIndex(slot))));
            Assert.Throws<ArgumentOutOfRangeException>("count", () => new SlotRun(new LevelIndex(11), 0));
        }

        [Fact]
        public void The_greybox_plan_has_a_generator_version_of_its_own()
        {
            GeneratorVersion greybox = CommittedGreybox.Plan.Content.GeneratorVersion;

            Assert.NotEqual(Plans.Golden.GeneratorVersion, greybox);
            Assert.NotEqual(Plans.Campaign.GeneratorVersion, greybox);
        }

        [Fact]
        public void A_plan_of_a_whole_warm_up_and_covered_segments_reads_with_its_couples()
        {
            GreyboxPlan plan = Assert.IsType<GreyboxPlanResult.Read>(GreyboxPlan.Of(PlanOf((4, Plain), (7, Plain), (3, Covered), (4, Covered)))).Plan;

            Assert.Equal(new[] { new SlotRun(new LevelIndex(11), 3), new SlotRun(new LevelIndex(14), 4) }, plan.Couples);
            Assert.Equal(18, plan.Length);
        }

        [Fact]
        public void A_plan_that_runs_on_without_end_is_no_greybox_plan()
        {
            var endless = new LotContentPlan(
                new GeneratorVersion(1),
                1,
                ReadOnlyArray.Of(Segment(11, Plain), new LotSegment(Option.None<int>(), ReadOnlyArray.Of(Covered))));

            Assert.Equal(new GreyboxPlanResult.NotGreybox(GreyboxPlanProblem.Endless, 1), GreyboxPlan.Of(endless));
        }

        [Fact]
        public void A_segment_across_the_warm_up_s_end_or_a_plan_that_ends_first_is_no_greybox_plan()
        {
            Assert.Equal(new GreyboxPlanResult.NotGreybox(GreyboxPlanProblem.WarmUpSplit, 1), GreyboxPlan.Of(PlanOf((10, Plain), (3, Covered))));
            Assert.Equal(new GreyboxPlanResult.NotGreybox(GreyboxPlanProblem.WarmUpSplit, 1), GreyboxPlan.Of(PlanOf((5, Plain), (5, Plain))));
        }

        [Fact]
        public void A_plan_of_the_warm_up_alone_is_no_greybox_plan()
        {
            Assert.Equal(new GreyboxPlanResult.NotGreybox(GreyboxPlanProblem.NoCouple, 0), GreyboxPlan.Of(PlanOf((11, Plain))));
        }

        [Fact]
        public void A_couple_of_a_plain_entry_or_of_two_entries_is_refused()
        {
            var twoEntries = new LotContentPlan(new GeneratorVersion(1), 1, ReadOnlyArray.Of(Segment(11, Plain), new LotSegment(Option.Some(4), ReadOnlyArray.Of(Covered, Covered))));

            Assert.Equal(new GreyboxPlanResult.NotGreybox(GreyboxPlanProblem.CoupleNotOneCoveredEntry, 2), GreyboxPlan.Of(PlanOf((11, Plain), (3, Covered), (3, Plain))));
            Assert.Equal(new GreyboxPlanResult.NotGreybox(GreyboxPlanProblem.CoupleNotOneCoveredEntry, 1), GreyboxPlan.Of(twoEntries));
        }

        [Fact]
        public void A_couple_of_fewer_slots_than_its_candidates_is_refused()
        {
            Assert.Equal(new GreyboxPlanResult.NotGreybox(GreyboxPlanProblem.CoupleTooFewSlots, 2), GreyboxPlan.Of(PlanOf((11, Plain), (3, Covered), (2, Covered))));
        }

        /// <summary>A plan of one-entry segments with these slot counts.</summary>
        private static LotContentPlan PlanOf(params (int Slots, LotSlotPlan Entry)[] segments) =>
            new(new GeneratorVersion(1), 1, ReadOnlyArray.CopyOf(segments.Select(segment => Segment(segment.Slots, segment.Entry))));

        private static LotSegment Segment(int slots, LotSlotPlan entry) => new(Option.Some(slots), ReadOnlyArray.Of(entry));

        private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);
    }
}
