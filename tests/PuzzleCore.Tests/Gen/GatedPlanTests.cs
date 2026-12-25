using System;
using System.IO;
using System.Linq;
using PuzzleCore.Gen;
using PuzzleCore.Jam;
using PuzzleCore.Packs;
using PuzzleCore.Randomness;
using PuzzleCore.Records;
using PuzzleCore.Tests.Support;
using PuzzleCore.Tests.Validation;
using PuzzleCore.Validation;
using Xunit;

namespace PuzzleCore.Tests.Gen
{
    /// <summary>
    /// Every way into a gated content plan (P10) plays the bot gates with Covered Lot's bots, and every way refuses a slot
    /// past a finite plan's end: the gate run, a slot graded alone, rungs, the sequence, the writer and the validator's
    /// slot source.
    /// </summary>
    public sealed class GatedPlanTests : IDisposable
    {
        private static readonly PackId Pack = PackId.Parse("gated-plan-test").Or(default);

        private readonly string _folder = Path.Combine(Path.GetTempPath(), "puzzle-gated-plan-" + Guid.NewGuid().ToString("N"));

        public GatedPlanTests() => Directory.CreateDirectory(_folder);

        public void Dispose() => Directory.Delete(_folder, recursive: true);

        [Fact]
        public void The_gate_run_and_a_slot_graded_alone_play_the_gates()
        {
            LotContentPlan plan = Read(PlanText(covered: false, gates: "{\"greedyAtMost\":1000,\"planner3AtLeast\":0}"));

            ReadOnlyArray<PackSlot> slots = LotGateRun.Build(Pack, plan, 3);
            LotGradeResult graded = LotGrading.Grade(Pack, plan, new LevelIndex(1));

            Assert.All(slots, slot => Assert.IsType<BuildResult.Built>(slot.Result));
            Assert.Equal(LotText.Write(((BuildResult.Built)slots[1].Result).Level.Level), LotText.Write(Assert.IsType<LotGradeResult.Graded>(graded).Lot.Built.Level));
        }

        [Fact]
        public void Rungs_counts_a_slot_the_gates_refuse_as_a_gates_reject_with_nothing_covered()
        {
            string refused = PlanFile(PlanText(covered: true, gates: "{\"greedyAtMost\":0,\"planner3AtLeast\":1000}"));

            CliResult result = CliProcess.Run("rungs", "gated-plan-test", "1", "1", "--plan", refused);
            string[] lines = result.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries);

            Assert.Equal(1, result.ExitCode);
            Assert.Equal("gated-plan-test-00 0000 plan=D1 REJECTED GatesRejected", lines[0]);
            Assert.Equal("D1: planned 1, built 0, plain rejected 0, cover rejected 0, gates rejected 1, rate 0 per mille (covering alone: none covered)", lines[1]);
        }

        [Fact]
        public void Rungs_builds_a_covered_slot_its_gates_pass()
        {
            string passing = PlanFile(PlanText(covered: true, gates: "{\"greedyAtMost\":1000}"));

            CliResult result = CliProcess.Run("rungs", "gated-plan-test", "1", "1", "--plan", passing);
            string[] lines = result.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries);

            Assert.Equal(0, result.ExitCode);
            Assert.StartsWith("gated-plan-test-00 0000 plan=D1 built rung=D1 ", lines[0], StringComparison.Ordinal);
            Assert.Equal("D1: planned 1, built 1, plain rejected 0, cover rejected 0, gates rejected 0, rate 1000 per mille (covering alone: 1000 per mille)", lines[1]);
        }

        [Fact]
        public void A_slot_past_a_finite_plan_s_end_is_refused_or_has_no_level()
        {
            LotContentPlan plan = Read(PlanText(covered: false, gates: "{\"greedyAtMost\":1000}"));
            LevelId past = LevelId.For(Pack, new LevelIndex(3)).Or(default);

            Assert.Equal("count", Assert.Throws<ArgumentOutOfRangeException>(() => LotPackSequence.First(Pack, plan, 4)).ParamName);
            Assert.Equal("slotCount", Assert.Throws<ArgumentOutOfRangeException>(() => LotPackWriter.Build(Pack, plan, 4)).ParamName);
            Assert.Equal("slot", Assert.Throws<ArgumentOutOfRangeException>(() => LotPackBuilder.Build(Pack, new LevelIndex(3), plan, NoveltyWindow.Empty, LotGateBots.Instance)).ParamName);

            var last = new LevelIndex(2);
            LotLevel board = Assert.IsType<BuildResult.Built>(LotPackBuilder.Build(Pack, last, plan, NoveltyWindow.Empty, LotGateBots.Instance)).Level.Level;
            var source = new LotSlotLevels(plan, LotGateBots.Instance);
            Assert.False(source.Find(ValidationRecords.NameOf(Pack, past, board)).HasValue);
            Assert.True(source.Find(ValidationRecords.NameOf(Pack, LevelId.For(Pack, last).Or(default), board)).HasValue);
        }

        [Fact]
        public void A_slot_gets_at_least_one_try()
        {
            LotSlotPlan slot = Plans.Golden.For(new LevelIndex(0));

            Assert.Equal("tries", Assert.Throws<ArgumentOutOfRangeException>(() => LotPackBuilder.Build(Pack, new LevelIndex(0), slot, 0, NoveltyWindow.Empty, NoGateBots.Instance)).ParamName);
            Assert.Equal("count", Assert.Throws<ArgumentOutOfRangeException>(() => LotGenerator.Tries(Pack, new LevelIndex(0), slot.Plain, NoveltyWindow.Empty, 0)).ParamName);
        }

        /// <summary>Three 5×5 slots, plain or covered at D1, each with the gates given.</summary>
        private static string PlanText(bool covered, string gates) =>
            "{\"format\":\"pc-lot-plan\",\"formatVersion\":1,\"generatorVersion\":4,\"triesPerSlot\":20,"
            + "\"boards\":[{\"name\":\"five\",\"width\":5,\"height\":5,\"colours\":3,\"sets\":3,\"bays\":5,\"minSlack\":1,\"maxSlack\":2,\"vanShare\":0,\"pillars\":0,\"minBlocked\":300}],"
            + "\"segments\":[{\"slots\":3,\"cycle\":[{\"board\":\"five\","
            + (covered ? "\"covers\":{\"count\":2,\"rung\":\"D1\",\"tags\":[\"Not\",\"Ahead\",\"Touch\"]}," : string.Empty)
            + "\"gates\":" + gates + "}]}]}";

        private static LotContentPlan Read(string text) => Assert.IsType<LotPlanReadResult.Read>(LotPlanJson.Read(text)).Plan;

        private string PlanFile(string text)
        {
            string path = Path.Combine(_folder, Guid.NewGuid().ToString("N") + ".plan.json");
            File.WriteAllText(path, text);
            return path;
        }
    }
}
