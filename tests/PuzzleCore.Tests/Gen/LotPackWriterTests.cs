using System;
using System.Collections.Generic;
using System.Linq;
using PuzzleCore.Gen;
using PuzzleCore.Jam;
using PuzzleCore.Packs;
using PuzzleCore.Randomness;
using PuzzleCore.Records;
using PuzzleCore.Tests.Jam;
using PuzzleCore.Tests.Support;
using Xunit;

namespace PuzzleCore.Tests.Gen
{
    /// <summary>
    /// The pack writer and its build report (P7, Q29, TC14), on rung-sample-01's slots 0-39: plain and covered levels, and
    /// slot 39, which the plain generator rejects.
    /// </summary>
    public sealed class LotPackWriterTests
    {
        private const int Slots = 40;
        private const int RejectedSlot = 39;

        private static readonly PackId Pack = PackId.Parse("rung-sample-01").Or(default);

        private static readonly Lazy<(GradedLotPack Built, List<(int Slot, bool Graded)> Heard)> Writing = new(Write);

        [Fact]
        public void The_writer_grades_every_built_slot_and_keeps_the_rejected_ones_apart()
        {
            GradedLotPack built = Writing.Value.Built;

            Assert.Equal(Enumerable.Range(0, Slots).Where(slot => slot != RejectedSlot), built.Levels.Select(lot => lot.Slot.Value));
            RejectedSlot rejected = Assert.Single(built.Rejected);
            Assert.Equal(RejectedSlot, rejected.Slot.Value);
            Assert.Equal(BuildFailure.PlainRejected, rejected.Rejection.Reason);
            Assert.Contains(built.Levels, lot => lot.Built.Level.IsCoveredLevel);
        }

        [Fact]
        public void Each_level_is_the_sequence_s_slot_graded()
        {
            // Two of them: slot 0 and covered slot 24. The pack's levels, not single builds, are what is graded.
            ReadOnlyArray<PackSlot> sequence = LotPackSequence.First(Pack, Plans.Golden, 25);
            foreach (int slot in new[] { 0, 24 })
            {
                GradedLot written = Writing.Value.Built.Levels.Single(lot => lot.Slot.Value == slot);
                GradedLot graded = Assert.IsType<LotGradeResult.Graded>(LotGrading.Grade(Pack, sequence[slot])).Lot;

                Assert.Equal((graded.Id, graded.Fingerprint, graded.Grade), (written.Id, written.Fingerprint, written.Grade));
                Assert.Equal((graded.Branching, graded.BuriedThird), (written.Branching, written.BuriedThird));
            }
        }

        [Fact]
        public void The_writer_holds_each_slot_to_the_novelty_window()
        {
            // The window holds slot 0's own level before the pack starts, so the writer's slot 0 must be another level,
            // and its grade that level's.
            BuiltLevel alone = Assert.IsType<BuildResult.Built>(LotPackBuilder.Build(Pack, new LevelIndex(0), Plans.Golden)).Level;

            GradedLot written = Assert.Single(LotPackWriter.Build(Pack, Plans.Golden, 1, NoveltyWindow.Empty.With(LotShape.Of(alone.Level))).Levels);

            Assert.NotEqual(LotShape.Of(alone.Level), LotShape.Of(written.Built.Level));
            Assert.Equal(LotText.Fingerprint(written.Built.Level), written.Fingerprint.Hex);
            Assert.Equal(LotGrades.Of(written.Built, Pack, new LevelIndex(0)), written.Grade);
        }

        [Fact]
        public void The_writer_s_gate_sees_the_levels_it_built_before()
        {
            // As LotPackSequenceTests: slot 0 pushes slot 1's own shape out of a full window, so slot 1 is built as alone.
            PackId campaign = PackId.Parse("campaign-jam").Or(default);
            BuiltLevel one = LotPackSequenceTests.Alone(1);

            GradedLotPack built = LotPackWriter.Build(campaign, Plans.Golden, 2, LotPackSequenceTests.FullWindowStartingWith(one));

            Assert.Equal(LotText.Fingerprint(one.Level), built.Levels[1].Fingerprint.Hex);
        }

        [Fact]
        public void A_slot_the_coverer_rejects_is_left_out_and_listed_too()
        {
            // cover-hunt-111160's slot 44 is a covered slot whose coverer gives up (LotGradingTests).
            GradedLotPack built = LotPackWriter.Build(PackId.Parse("cover-hunt-111160").Or(default), Plans.Golden, 45);

            Assert.Contains(built.Rejected, rejected => rejected.Slot.Value == 44 && rejected.Rejection.Reason == BuildFailure.CoverRejected);
            Assert.DoesNotContain(built.Levels, lot => lot.Slot.Value == 44);
            Assert.Contains("\ncover-hunt-111160-0044,44,CoverRejected,\n", LotBuildReport.Write(built), StringComparison.Ordinal);
        }

        [Fact]
        public void The_writer_tells_of_every_slot_in_order()
        {
            Assert.Equal(
                Enumerable.Range(0, Slots).Select(slot => (slot, slot != RejectedSlot)),
                Writing.Value.Heard);
        }

        [Fact]
        public void The_container_is_the_header_and_each_level_s_text_under_its_slot_id()
        {
            GradedLotPack built = Writing.Value.Built;

            PackFile file = LotPackWriter.ContainerOf(built);

            Assert.Equal(
                (GameKind.Jam, Pack, PackVersion.First, LotText.RulesVersion, new GeneratorVersion(1)),
                (file.Game, file.Pack, file.PackVersion, file.RulesVersion, file.GeneratorVersion));
            Assert.Equal(
                built.Levels.Select(lot => new PackLevel(LevelId.For(Pack, lot.Slot).Or(default), lot.Slot, lot.Fingerprint, LotText.Write(lot.Built.Level))),
                file.Levels);
            Assert.Empty(file.Retired);
            Assert.Equal(file, Assert.IsType<PackReadResult.Read>(PackJson.Read(PackJson.Write(file))).File);
        }

        [Fact]
        public void The_build_report_lists_each_rejected_slot_with_its_tries()
        {
            GradedLotPack built = Writing.Value.Built;
            var plain = Assert.IsType<GenerateResult.Rejected>(LotGenerator.Generate(Pack, new LevelIndex(RejectedSlot), Plans.Golden.For(new LevelIndex(RejectedSlot)).Plain));

            string report = LotBuildReport.Write(built);

            Assert.Equal(
                LotBuildReport.Header + "\nrung-sample-01-0039,39,PlainRejected," + string.Join(";", plain.Tries.Select(failure => failure.ToString())) + "\n",
                report);
        }

        [Fact]
        public void The_build_report_names_every_reason_and_failure()
        {
            var pack = new GradedLotPack(
                Pack, Plans.Golden.GeneratorVersion,
                Array.Empty<GradedLot>(),
                new[]
                {
                    Rejected(7, BuildFailure.PlainRejected, Enum.GetValues<TryFailure>()),
                    Rejected(44, BuildFailure.CoverRejected),
                    Rejected(45, BuildFailure.GatesRejected, new[] { TryFailure.SlackOutOfBand, TryFailure.GreedyAboveCap }),
                });

            Assert.Equal(
                "level_id,slot,reason,generator_tries\n"
                + "rung-sample-01-0007,7,PlainRejected,"
                + "NoExitOrder;NoPlacement;LoaderRejected;TooFewBlocked;SolverBudget;SlackOutOfBand;WitnessUnsolvable;NotNovel;"
                + "GreedyAboveCap;Planner1BelowFloor;Planner3BelowBand;Planner3AboveBand\n"
                + "rung-sample-01-0044,44,CoverRejected,\n"
                + "rung-sample-01-0045,45,GatesRejected,SlackOutOfBand;GreedyAboveCap\n",
                LotBuildReport.Write(pack));
        }

        [Fact]
        public void A_pack_with_no_rejected_slot_has_a_report_of_its_header_alone()
        {
            Assert.Equal("level_id,slot,reason,generator_tries\n", LotBuildReport.Write(new GradedLotPack(Pack, Plans.Golden.GeneratorVersion, Array.Empty<GradedLot>())));
        }

        [Fact]
        public void A_graded_pack_refuses_rejected_slots_out_of_order_twice_or_among_its_levels()
        {
            GradedLot level = Assert.IsType<LotGradeResult.Graded>(LotGrading.Grade(Pack, Plans.Golden, new LevelIndex(0))).Lot;

            AssertRefused(Array.Empty<GradedLot>(), Rejected(8, BuildFailure.PlainRejected), Rejected(7, BuildFailure.PlainRejected));
            AssertRefused(Array.Empty<GradedLot>(), Rejected(7, BuildFailure.PlainRejected), Rejected(7, BuildFailure.CoverRejected));
            AssertRefused(new[] { level }, Rejected(0, BuildFailure.PlainRejected));
        }

        [Fact]
        public void A_pack_with_no_room_for_a_rejected_slot_s_id_is_refused()
        {
            PackId longPack = PackId.Parse(new string('p', 60)).Or(default);

            ArgumentException refusal = Assert.Throws<ArgumentException>(
                () => new GradedLotPack(longPack, Plans.Golden.GeneratorVersion, Array.Empty<GradedLot>(), new[] { Rejected(0, BuildFailure.PlainRejected) }));

            Assert.Equal("rejected", refusal.ParamName);
        }

        [Fact]
        public void The_writer_refuses_a_pack_with_no_room_for_its_ids_and_a_negative_count()
        {
            PackId longPack = PackId.Parse(new string('p', 60)).Or(default);

            Assert.Equal("pack", Assert.Throws<ArgumentException>(() => LotPackWriter.Build(longPack, Plans.Golden, 1)).ParamName);
            Assert.Equal("slotCount", Assert.Throws<ArgumentOutOfRangeException>(() => LotPackWriter.Build(Pack, Plans.Golden, -1)).ParamName);
            Assert.Empty(LotPackWriter.Build(longPack, Plans.Golden, 0).Levels);
        }

        private static (GradedLotPack, List<(int, bool)>) Write()
        {
            var heard = new List<(int, bool)>();
            GradedLotPack built = LotPackWriter.Build(Pack, Plans.Golden, Slots, (slot, result) => heard.Add((slot.Slot.Value, result is LotGradeResult.Graded)));
            return (built, heard);
        }

        private static RejectedSlot Rejected(int slot, BuildFailure reason, params TryFailure[] tries) =>
            new(new LevelIndex(slot), new BuildResult.Rejected(reason) { GeneratorTries = ReadOnlyArray.Of(tries) });

        private static void AssertRefused(GradedLot[] levels, params RejectedSlot[] rejected)
        {
            ArgumentException refusal = Assert.Throws<ArgumentException>(() => new GradedLotPack(Pack, Plans.Golden.GeneratorVersion, levels, rejected));

            Assert.Equal("rejected", refusal.ParamName);
        }
    }
}
