using System;
using System.Globalization;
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
        private static readonly TryFailure[] GateRefusals = { TryFailure.GreedyAboveCap, TryFailure.Planner1BelowFloor, TryFailure.Planner3BelowBand, TryFailure.Planner3AboveBand };

        [Fact]
        public void The_validator_finds_every_level_of_the_written_campaign_pack()
        {
            LotPack pack = CommittedCampaign.Pack;
            var validator = new LotReplayValidator(new PackedLotLevels(pack));
            Assert.Equal(Plans.CampaignLength - CommittedCampaign.Rejects.Count, pack.Levels.Count);
            foreach (PackedLot level in pack.Levels)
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
            PackFile file = CommittedCampaign.Container;

            Assert.Equal(
                (Plans.Campaign.GeneratorVersion, LotText.RulesVersion, PackVersion.First),
                (file.GeneratorVersion, file.RulesVersion, file.PackVersion));
            Assert.Empty(file.Retired);
        }

        [Fact]
        public void A_slot_the_pack_left_out_and_another_pack_s_ids_are_not_found()
        {
            LotLevel first = CommittedCampaign.Pack.Levels[0].Lot;
            var source = new PackedLotLevels(CommittedCampaign.Pack);

            Assert.All(CommittedCampaign.Rejects, reject => Assert.False(source.Find(NameOf(CampaignJam, IdOf(CampaignJam, reject.Slot), first)).HasValue));
            Assert.False(source.Find(NameOf(CampaignJam, IdOf(CampaignJam, Plans.CampaignLength), first)).HasValue);
            Assert.False(source.Find(NameOf(CampaignJam, LevelId.Parse("six-by-six").Or(default), first)).HasValue);
            Assert.False(source.Find(NameOf(PackId.Parse("golden-gen").Or(default), IdOf(CampaignJam, 0), first)).HasValue);
        }

        [Fact]
        public void A_board_that_an_update_replaced_is_found_by_its_fingerprint_beside_the_current_one()
        {
            PackId pack = PackId.Parse("revised-pack").Or(default);
            LevelId id = IdOf(pack, 0);
            LotLevel[] boards = CommittedCampaign.Pack.Levels.Take(4).Select(level => level.Lot).ToArray();
            PackedLot At0(LotLevel board) => new(id, new LevelIndex(0), board);
            var source = new PackedLotLevels(new LotPack(pack, Levels: ReadOnlyArray.Of(At0(boards[0])), Retired: ReadOnlyArray.Of(At0(boards[1]), At0(boards[2]))));

            Assert.Equal(boards.Take(3).Select(board => Option.Some(board)), boards.Take(3).Select(board => source.Find(NameOf(pack, id, board))));
            Assert.False(source.Find(NameOf(pack, id, boards[3])).HasValue);
        }

        [Fact]
        public void Each_pack_s_levels_are_found_under_its_own_id()
        {
            PackId other = PackId.Parse("other-pack").Or(default);
            PackedLot first = CommittedCampaign.Pack.Levels[0];
            var otherPack = new LotPack(other, Levels: ReadOnlyArray.Of(first with { Level = IdOf(other, 0) }), Retired: ReadOnlyArray.Empty<PackedLot>());
            var source = new PackedLotLevels(CommittedCampaign.Pack, otherPack);

            Assert.Equal(Option.Some(first.Lot), source.Find(NameOf(other, IdOf(other, 0), first.Lot)));
            Assert.Equal(Option.Some(first.Lot), source.Find(NameOf(CampaignJam, IdOf(CampaignJam, 0), first.Lot)));
            Assert.False(source.Find(NameOf(other, IdOf(CampaignJam, 0), first.Lot)).HasValue);
        }

        [Fact]
        public void Two_packs_of_one_id_are_refused()
        {
            Assert.Equal("packs", Assert.Throws<ArgumentException>(() => new PackedLotLevels(CommittedCampaign.Pack, CommittedCampaign.Pack)).ParamName);
        }

        [Fact]
        public void The_presentation_file_and_build_report_beside_the_pack_list_its_levels_and_its_rejects()
        {
            PackFile pack = CommittedCampaign.Container;
            int[] rejected = CommittedCampaign.Rejects.Select(reject => reject.Slot).ToArray();

            Assert.Equal(
                pack.Levels.Select(level => (level.Level, level.Slot, level.Fingerprint)),
                CommittedCampaign.Presentation.Levels.Select(level => (level.Level, level.Slot, level.Fingerprint)));
            Assert.Equal(LotBuildReport.Header, CommittedCampaign.ReportHeader);
            Assert.Equal(
                Enumerable.Range(0, Plans.CampaignLength).Where(slot => !rejected.Contains(slot)),
                pack.Levels.Select(level => level.Slot.Value));
        }

        [Fact]
        public void Each_line_of_the_build_report_is_a_reject_of_the_campaign_plan_s_build()
        {
            // A plain or a gates reject lists every one of the plan's tries; a gates reject has a gate refusal among them, a
            // plain reject none; a cover reject lists none (the coverer had its own tries).
            int tries = Plans.Campaign.TriesPerSlot;
            Assert.All(CommittedCampaign.Rejects, reject =>
            {
                int refusals = reject.GeneratorTries.Count(failure => GateRefusals.Contains(failure));
                (int Tries, bool Refused) expected = reject.Reason switch
                {
                    BuildFailure.PlainRejected => (tries, false),
                    BuildFailure.GatesRejected => (tries, true),
                    BuildFailure.CoverRejected => (0, false),
                    _ => throw new InvalidOperationException("BuildFailure is a closed set."),
                };

                Assert.Equal(
                    (IdOf(CampaignJam, reject.Slot).Value, expected.Tries, expected.Refused),
                    (reject.LevelId, reject.GeneratorTries.Count, refusals > 0));
            });
        }

        private static LevelId IdOf(PackId pack, int slot) => LevelId.For(pack, new LevelIndex(slot)).TryGet(out LevelId id)
            ? id
            : throw new InvalidOperationException("No id for slot " + slot.ToString(CultureInfo.InvariantCulture));
    }
}
