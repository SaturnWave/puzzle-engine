using System;
using System.Collections.Generic;
using System.Globalization;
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
    /// The campaign's provisional plan (P10): every setting one the bench pack measures the default budgets on (P9, and
    /// P10's gate), Q13's aim for the covers, a version of its own, and the committed campaign pack, which must be what the
    /// plan builds.
    /// </summary>
    public sealed class CampaignPlanTests
    {
        [Fact]
        public void Every_setting_of_the_campaign_is_one_the_bench_measures()
        {
            // P10's gate: a setting outside the bench plan is added to the bench pack first. The bench measures the budgets at
            // the caps (8x8, 24 vehicles, 5 covers), where a smaller lot, fewer vehicles or fewer covers make a smaller search,
            // so the campaign's stay within them; each of its bays (with their slack band), colours, van shares, pillars and
            // interlock gates must be a value the bench takes. This checks values one by one: the campaign's combinations of
            // them (4 bays on the small boards) and its narrower tag families are measured on its own levels by the gate
            // run, which runs every clue check with its default budget.
            LotPlan[] bench = LotBenchPlan.Shapes.Select(shape => shape.Plan).Distinct().ToArray();
            foreach (LotSlotPlan slot in Plans.Campaign.Segments.SelectMany(segment => segment.Cycle))
            {
                LotPlan plain = slot.Plain;
                string board = plain.ToString();
                Assert.True(plain.Width <= LotBenchPlan.LotSide && plain.Height <= LotBenchPlan.LotSide, "a lot larger than the bench's: " + board);
                Assert.True(plain.Sets * LotSolver.SetSize <= LotBenchPlan.Vehicles, "more vehicles than the bench's: " + board);
                Assert.True(!slot.Covers.TryGet(out CoverPlan? covers) || covers.Covers <= LotBenchPlan.Covers, "more covers than the bench's: " + board);
                Assert.True(bench.Any(measured => measured.Bays == plain.Bays && measured.MinSlack <= plain.MinSlack && plain.MaxSlack <= measured.MaxSlack), "bays or a slack band the bench does not take: " + board);
                Assert.True(bench.Any(measured => measured.Colours == plain.Colours), "colours the bench does not take: " + board);
                Assert.True(bench.Any(measured => measured.VanShare == plain.VanShare), "a van share the bench does not take: " + board);
                Assert.True(bench.Any(measured => measured.Pillars == plain.Pillars), "pillars the bench does not take: " + board);
                Assert.True(bench.Any(measured => measured.MinBlocked == plain.MinBlocked), "an interlock gate the bench does not take: " + board);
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
                Assert.True(grade.Plan.PeakPar.TryGet(out CapacityCount peakPar), "no PeakPar at " + packed.Level.Value);
                int slack = lot.Bays.Value - peakPar.Value;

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
        public void The_first_slot_of_each_entry_of_the_campaign_plan_is_what_the_plan_builds_now()
        {
            // Each cycle entry's first slot is rebuilt as the pack sequence builds it: novel against the 20 committed levels
            // before it, with its bot gates. A changed board, covers or gate that changes that slot, with packs/jam left as
            // it was, fails here; rebuild packs/jam with "gen campaign-jam <its length> <outDir> --plan
            // packs/jam/campaign-jam.plan.json". A change that alters only later slots (a gate that binds there, a budget)
            // still needs that rebuild and a new generator version (Q29); the gate's full rebuild compares every slot.
            IReadOnlyList<PackedLot> committed = CommittedCampaign.Pack.Levels;
            foreach (int slot in FirstSlotOfEachEntry(Plans.Campaign))
            {
                NoveltyWindow recent = committed.Where(level => level.Slot.Value < slot).TakeLast(NoveltyWindow.Size)
                    .Aggregate(NoveltyWindow.Empty, (window, level) => window.With(LotShape.Of(level.Lot)));
                BuildResult rebuilt = LotPackBuilder.Build(CampaignJam, new LevelIndex(slot), Plans.Campaign, recent, LotGateBots.Instance);
                string expected = committed.Where(level => level.Slot.Value == slot).Select(level => LotText.Write(level.Lot))
                    .Concat(CommittedCampaign.Rejects.Where(reject => reject.Slot == slot).Select(reject => reject.Reason.ToString()))
                    .Single();
                string actual = rebuilt switch
                {
                    BuildResult.Built built => LotText.Write(built.Level.Level),
                    BuildResult.Rejected rejected => rejected.Reason.ToString(),
                    _ => throw new InvalidOperationException("BuildResult is a closed set."),
                };

                Assert.True(expected == actual, "slot " + slot.ToString(CultureInfo.InvariantCulture) + " is not what the plan builds now");
            }
        }

        /// <summary>The first slot of each entry of each segment's cycle, in slot order.</summary>
        private static IEnumerable<int> FirstSlotOfEachEntry(LotContentPlan plan)
        {
            int start = 0;
            foreach (LotSegment segment in plan.Segments)
            {
                int slots = segment.Slots.TryGet(out int count) ? count : segment.Cycle.Count;
                for (int entry = 0; entry < Math.Min(slots, segment.Cycle.Count); entry++)
                {
                    yield return start + entry;
                }

                start += slots;
            }
        }
    }
}
