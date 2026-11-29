using System;
using System.Globalization;
using System.IO;
using System.Linq;
using PuzzleCore.Gen;
using PuzzleCore.Jam;
using PuzzleCore.Packs;
using PuzzleCore.Play;
using PuzzleCore.Randomness;
using PuzzleCore.Records;
using PuzzleCore.Rules;
using PuzzleCore.Search;
using PuzzleCore.Tests.Support;
using PuzzleCore.Validation;
using Xunit;
using static PuzzleCore.Tests.Validation.ValidationRecords;

namespace PuzzleCore.Tests.Validation
{
    /// <summary>
    /// The embedded-pack source (P7) over the written campaign pack, packs/jam: campaign-jam's slots under the campaign's
    /// plan (P10), less the slots the builder rejected, which the build report beside it lists. The presentation file
    /// beside it lists the same levels.
    /// </summary>
    public sealed class PackedLotLevelsTests
    {
        private static readonly Lazy<PackFile> Campaign = new(() => Assert.IsType<PackReadResult.Read>(PackJson.Read(Committed("campaign-jam.pack.json"))).File);

        private static readonly Lazy<LotPack> Loaded = new(() => Assert.IsType<LotPackLoadResult.Loaded>(LotPackLoader.Load(Campaign.Value)).Pack);

        [Fact]
        public void The_validator_finds_every_level_of_the_written_campaign_pack()
        {
            var validator = new LotReplayValidator(new PackedLotLevels(Loaded.Value));
            Assert.Equal(CampaignLength() - RejectedSlots().Length, Loaded.Value.Levels.Count);
            foreach (PackedLot level in Loaded.Value.Levels)
            {
                var rules = new JamRules(level.Lot);
                var solved = Assert.IsType<SolveResult<Exit>.Solved>(LotSolver.SolveFrom(level.Lot, rules.Start, new NodeBudget(1_000_000)));
                string record = Write(CampaignJam, level.Level.Value, level.Lot, PlayMode.Campaign, solved.Path.Select(exit => Move(exit.Piece.Value)).ToArray());

                Assert.Equal(
                    new ReplayVerdict.Valid(new Outcome.Won(), new MoveCount(level.Lot.VehicleCount), SpareUsed: false),
                    validator.Validate(record));
            }
        }

        [Fact]
        public void The_written_campaign_pack_carries_the_engine_s_versions()
        {
            // A new generator version of the campaign's plan needs packs/jam rebuilt with
            // "gen campaign-jam <its length> <outDir> --plan packs/jam/campaign-jam.plan.json".
            PackFile file = Campaign.Value;

            Assert.Equal(
                (Plans.Campaign.GeneratorVersion, LotText.RulesVersion, PackVersion.First),
                (file.GeneratorVersion, file.RulesVersion, file.PackVersion));
            Assert.Empty(file.Retired);
        }

        [Fact]
        public void A_slot_the_pack_left_out_and_another_pack_s_ids_are_not_found()
        {
            var source = new PackedLotLevels(Loaded.Value);

            Assert.NotEmpty(RejectedSlots());
            Assert.False(source.Find(CampaignJam, IdOf(CampaignJam, RejectedSlots()[0])).HasValue);
            Assert.False(source.Find(CampaignJam, IdOf(CampaignJam, CampaignLength())).HasValue);
            Assert.False(source.Find(CampaignJam, LevelId.Parse("six-by-six").Or(default)).HasValue);
            Assert.False(source.Find(PackId.Parse("golden-gen").Or(default), IdOf(CampaignJam, 0)).HasValue);
        }

        [Fact]
        public void Each_pack_s_levels_are_found_under_its_own_id()
        {
            PackId other = PackId.Parse("other-pack").Or(default);
            PackedLot first = Loaded.Value.Levels[0];
            var otherPack = new LotPack(other, ReadOnlyArray.Of(first with { Level = IdOf(other, 0) }));
            var source = new PackedLotLevels(Loaded.Value, otherPack);

            Assert.Equal(Option.Some(first.Lot), source.Find(other, IdOf(other, 0)));
            Assert.Equal(Option.Some(first.Lot), source.Find(CampaignJam, IdOf(CampaignJam, 0)));
            Assert.False(source.Find(other, IdOf(CampaignJam, 0)).HasValue);
        }

        [Fact]
        public void Two_packs_of_one_id_are_refused()
        {
            Assert.Equal("packs", Assert.Throws<ArgumentException>(() => new PackedLotLevels(Loaded.Value, Loaded.Value)).ParamName);
        }

        [Fact]
        public void The_presentation_file_and_build_report_beside_the_pack_list_its_levels_and_its_rejects()
        {
            var presentation = Assert.IsType<PresentationReadResult.Read>(PresentationJson.Read(Committed("campaign-jam.presentation.json"))).File;
            string[] report = Committed("campaign-jam.build.csv").Split('\n', StringSplitOptions.RemoveEmptyEntries);

            Assert.Equal(
                Campaign.Value.Levels.Select(level => (level.Level, level.Slot, level.Fingerprint)),
                presentation.Levels.Select(level => (level.Level, level.Slot, level.Fingerprint)));
            Assert.Equal(LotBuildReport.Header, report[0]);
            Assert.Equal(
                Enumerable.Range(0, CampaignLength()).Where(slot => !RejectedSlots().Contains(slot)),
                Campaign.Value.Levels.Select(level => level.Slot.Value));
        }

        private static string Committed(string file) => File.ReadAllText(RepositoryLayout.FullPath("packs/jam/" + file));

        private static int CampaignLength() => Plans.Campaign.Length.TryGet(out int length)
            ? length
            : throw new InvalidOperationException("The campaign's plan runs on without end.");

        /// <summary>The slots the build report beside the pack lists, in its order.</summary>
        private static int[] RejectedSlots() => Committed("campaign-jam.build.csv").Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Skip(1)
            .Select(line => int.Parse(line.Split(',')[1], NumberStyles.None, CultureInfo.InvariantCulture))
            .ToArray();

        private static LevelId IdOf(PackId pack, int slot) => LevelId.For(pack, new LevelIndex(slot)).TryGet(out LevelId id)
            ? id
            : throw new InvalidOperationException("No id for slot " + slot.ToString(CultureInfo.InvariantCulture));
    }
}
