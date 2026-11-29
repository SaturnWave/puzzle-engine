using System;
using System.Linq;
using PuzzleCore.Gen;
using PuzzleCore.Jam;
using PuzzleCore.Packs;
using PuzzleCore.Search;
using PuzzleCore.Tests.Support;
using Xunit;
using static PuzzleCore.Tests.Validation.ValidationRecords;

namespace PuzzleCore.Tests.Gen
{
    /// <summary>
    /// The campaign's provisional plan (P10): every board within the shapes the bench pack measured (the content the
    /// default budgets were set for, P9), Q13's aim for the covers, a version of its own, and the committed campaign pack,
    /// which must be what the plan builds.
    /// </summary>
    public sealed class CampaignPlanTests
    {
        [Fact]
        public void Every_slot_of_the_campaign_stays_within_the_shapes_the_bench_measured()
        {
            // The bench (P9) measured the budgets on 8x8 lots with 24 vehicles, 5-7 bays, 5 or 6 colours, slack up to 3 and
            // 5 covers. Smaller lots, fewer vehicles and fewer bays make a smaller search; the campaign's own bench run (P10,
            // "bench 0 500 --plan packs/jam/campaign-jam.plan.json") ran no budget out on its 4-bay boards.
            LotPlan bench = LotBenchPlan.For(new LevelIndex(0));
            int benchBays = LotBenchPlan.Shapes.Max(shape => shape.Bays);
            int benchColours = LotBenchPlan.Shapes.Max(shape => shape.Colours);
            foreach (LotSlotPlan slot in Plans.Campaign.Segments.SelectMany(segment => segment.Cycle))
            {
                LotPlan plain = slot.Plain;
                Assert.True(plain.Width <= bench.Width && plain.Height <= bench.Height, "a lot larger than the bench's");
                Assert.True(plain.Sets <= bench.Sets, "more vehicles than the bench's");
                Assert.True(plain.Bays <= benchBays, "more bays than the bench's most");
                Assert.True(plain.Colours <= benchColours, "more colours than the bench's most");
                Assert.True(plain.MaxSlack <= bench.MaxSlack, "more slack than the bench's most");
                Assert.True(!slot.Covers.TryGet(out CoverPlan? covers) || covers.Covers <= LotBenchPlan.Covers, "more covers than the bench's");
            }
        }

        [Fact]
        public void The_first_covered_level_comes_well_before_level_25_and_more_than_one_level_in_five_is_covered()
        {
            int length = Plans.CampaignLength;
            bool[] covered = Enumerable.Range(0, length).Select(slot => Plans.Campaign.For(new LevelIndex(slot)).Covers.HasValue).ToArray();
            int firstCovered = Array.IndexOf(covered, true);

            Assert.True(firstCovered >= 0 && firstCovered < 15, "no covered slot well before level 25");
            Assert.True(covered.Count(isCovered => isCovered) * 5 > length, "a covered share of 1 in 5 or less");
        }

        [Fact]
        public void The_campaign_plan_has_a_generator_version_of_its_own()
        {
            Assert.True(Plans.Campaign.GeneratorVersion.Value > Plans.Golden.GeneratorVersion.Value);
        }

        [Fact]
        public void The_committed_campaign_pack_holds_the_campaign_plan_s_slots_at_its_version()
        {
            PackFile pack = CommittedCampaign.Container;

            Assert.Equal(Plans.Campaign.GeneratorVersion, pack.GeneratorVersion);
            Assert.Equal(
                Enumerable.Range(0, Plans.CampaignLength),
                pack.Levels.Select(level => level.Slot.Value).Concat(CommittedCampaign.Rejects.Select(reject => reject.Slot)).OrderBy(slot => slot));
        }

        [Fact]
        public void Every_level_of_the_committed_campaign_pack_has_its_slot_plan_s_shape()
        {
            // Pillars are left out: the plan's count is a most, and a few levels have fewer.
            PresentationFile presentation = CommittedCampaign.Presentation;
            Assert.Equal(CommittedCampaign.Pack.Levels.Count, presentation.Levels.Count);
            for (int index = 0; index < presentation.Levels.Count; index++)
            {
                PackedLot packed = CommittedCampaign.Pack.Levels[index];
                LevelGrade grade = presentation.Levels[index].Grade;
                LotSlotPlan slot = Plans.Campaign.For(packed.Slot);
                LotPlan plain = slot.Plain;
                LotLevel lot = packed.Lot;
                (int Covers, LevelKind Kind, Option<DeductionRung> Rung, TagFamilies Families) planned = slot.Covers.TryGet(out CoverPlan? covers)
                    ? (covers.Covers, LevelKind.Think, Option.Some(covers.Rung), covers.TagFamilies)
                    : (0, LevelKind.Plan, Option.None<DeductionRung>(), TagFamilies.All);
                Option<DeductionRung> rung = grade.Deduction.TryGet(out DeductionGrade.Graded? deduction) ? Option.Some(deduction.Rung) : Option.None<DeductionRung>();
                int slack = lot.Bays.Value - grade.Plan.PeakPar.Or(default).Value;

                Assert.Equal(packed.Slot, presentation.Levels[index].Slot);
                Assert.Equal(
                    (packed.Slot, plain.Width, plain.Height, plain.Bays, plain.Sets * LotSolver.SetSize, plain.Colours, planned.Covers, planned.Kind, planned.Rung),
                    (packed.Slot, (int)lot.Size.Width, (int)lot.Size.Height, (int)lot.Bays.Value, lot.VehicleCount,
                        lot.Vehicles.Select(vehicle => vehicle.Colour).Distinct().Count(), lot.Vehicles.Count(vehicle => vehicle.StartsCovered), grade.Kind, rung));
                Assert.True(slack >= plain.MinSlack && slack <= plain.MaxSlack, "slack out of the plan's band at " + packed.Level.Value);
                Assert.True(lot.Clues.All(planned.Families.Allows), "a tag of a family the plan leaves out at " + packed.Level.Value);
            }
        }

        [Fact]
        public void The_committed_campaign_pack_s_first_slots_are_what_the_plan_builds_now()
        {
            // A changed plan (a gate, a board, a slack band) with packs/jam left as it was fails here: rebuild packs/jam
            // with "gen campaign-jam <its length> <outDir> --plan packs/jam/campaign-jam.plan.json". The first ten slots are
            // the teaching boards, which build fast, and every later slot's novelty window starts from them.
            const int slots = 10;
            GradedLotPack built = LotPackWriter.Build(CampaignJam, Plans.Campaign, slots);

            Assert.Equal(
                CommittedCampaign.Container.Levels.Where(level => level.Slot.Value < slots).Select(level => (level.Slot, level.Fingerprint)),
                built.Levels.Select(level => (level.Slot, level.Fingerprint)));
        }
    }
}
