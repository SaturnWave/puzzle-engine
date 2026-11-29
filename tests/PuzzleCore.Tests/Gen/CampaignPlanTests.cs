using System;
using System.IO;
using System.Linq;
using PuzzleCore.Gen;
using PuzzleCore.Jam;
using PuzzleCore.Packs;
using PuzzleCore.Tests.Support;
using Xunit;

namespace PuzzleCore.Tests.Gen
{
    /// <summary>
    /// The campaign's provisional plan (P10): every board within the bench pack's size (the size the default budgets were
    /// set for, P9), Q13's aim for the covers, a version of its own, and the committed campaign pack built from it.
    /// </summary>
    public sealed class CampaignPlanTests
    {
        [Fact]
        public void Every_slot_of_the_campaign_stays_within_the_bench_pack_s_size()
        {
            foreach (LotSlotPlan slot in Plans.Campaign.Segments.SelectMany(segment => segment.Cycle))
            {
                LotPlan plain = slot.Plain;
                Assert.True(plain.Width <= LotBenchPlan.LotSide && plain.Height <= LotBenchPlan.LotSide, "a board larger than the bench's");
                Assert.True(plain.Sets * LotSolver.SetSize <= LotBenchPlan.Vehicles, "more vehicles than the bench's");
                Assert.True(plain.Bays <= BayCount.MaxAtLoad, "more bays than the bench's");
                Assert.True(plain.Colours <= LotText.ColourLetters.Length, "more colours than the bench's");
                Assert.True(plain.MaxSlack <= 3, "more slack than the bench's");
                Assert.True(!slot.Covers.TryGet(out CoverPlan? covers) || covers.Covers <= LotBenchPlan.Covers, "more covers than the bench's");
            }
        }

        [Fact]
        public void The_first_covered_level_comes_well_before_level_25_and_more_than_one_level_in_five_is_covered()
        {
            LotContentPlan campaign = Plans.Campaign;
            Assert.True(campaign.Length.TryGet(out int length), "the campaign runs on without end");
            bool[] covered = Enumerable.Range(0, length).Select(slot => campaign.For(new LevelIndex(slot)).Covers.HasValue).ToArray();

            Assert.True(Array.IndexOf(covered, true) < 15, "the first covered slot is not well before level 25");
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
            PackFile pack = Assert.IsType<PackReadResult.Read>(PackJson.Read(File.ReadAllText(RepositoryLayout.FullPath("packs/jam/campaign-jam.pack.json")))).File;
            Assert.True(Plans.Campaign.Length.TryGet(out int length), "the campaign runs on without end");

            Assert.Equal(Plans.Campaign.GeneratorVersion, pack.GeneratorVersion);
            Assert.True(pack.Levels.Count > length * 9 / 10, "a tenth of the campaign's slots or more left out");
            Assert.True(pack.Levels[pack.Levels.Count - 1].Slot.Value < length);
        }
    }
}
