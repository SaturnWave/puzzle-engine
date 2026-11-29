using System;
using System.Linq;
using PuzzleCore.Bot;
using PuzzleCore.Bot.Jam;
using PuzzleCore.Gen;
using PuzzleCore.Jam;
using PuzzleCore.Packs;
using PuzzleCore.Randomness;
using PuzzleCore.Tests.Support;
using Xunit;

namespace PuzzleCore.Tests.Gen
{
    /// <summary>
    /// The bot gates' bots in PuzzleCore.Gen (P10): each gated bot is the sim profile of its name, its figure is sim's for
    /// the same level and slot, and a pack built from a gated plan holds only levels whose sim figures keep the gates.
    /// </summary>
    public sealed class LotGateBotsTests
    {
        private static readonly PackId Pack = PackId.Parse("gate-bots-test").Or(default);

        /// <summary>Six 6×6 slots, the second and fifth covered at D1, every slot with a greedy cap and a Planner3 band.</summary>
        private const string GatedPlan =
            "{\"format\":\"pc-lot-plan\",\"formatVersion\":1,\"generatorVersion\":3,\"triesPerSlot\":40,"
            + "\"boards\":[{\"name\":\"six\",\"width\":6,\"height\":6,\"colours\":3,\"sets\":4,\"bays\":5,\"minSlack\":0,\"maxSlack\":1,\"vanShare\":150,\"pillars\":1,\"minBlocked\":400}],"
            + "\"segments\":[{\"slots\":6,\"cycle\":["
            + "{\"board\":\"six\",\"gates\":{\"greedyAtMost\":900,\"planner3AtLeast\":700}},"
            + "{\"board\":\"six\",\"covers\":{\"count\":2,\"rung\":\"D1\",\"tags\":[\"Not\"]},\"gates\":{\"greedyAtMost\":900,\"planner1AtLeast\":500}},"
            + "{\"board\":\"six\",\"gates\":{\"greedyAtMost\":700,\"planner3AtLeast\":600,\"planner3AtMost\":990}}]}]}";

        [Theory]
        [InlineData(GatedBot.Greedy, BotProfileId.Greedy)]
        [InlineData(GatedBot.Planner1, BotProfileId.Planner1)]
        [InlineData(GatedBot.Planner3, BotProfileId.Planner3)]
        public void Each_gated_bot_is_the_sim_profile_of_its_name_and_wins_as_often_as_in_sim(GatedBot bot, BotProfileId id)
        {
            var slot = new LevelIndex(34);
            BuiltLevel level = Assert.IsType<BuildResult.Built>(LotPackBuilder.Build(Pack, slot, Plans.Golden)).Level;
            BotProfile profile = LotGateBots.ProfileOf(bot);

            Assert.Equal(id, profile.Id);
            Assert.Same(LotBots.Profiles.Single(known => known.Id == id), profile);
            Assert.Equal(
                LotSim.PlayProfile(Pack, slot, level, profile, new SimSettings(new WorkerCount(1), WithFailCauses: true)).WonPerMille,
                LotGateBots.Instance.WonPerMille(bot, Pack, slot, level));
        }

        [Fact]
        public void Greedy_s_gate_figure_is_the_level_s_greedy_win()
        {
            var slot = new LevelIndex(12);
            BuiltLevel level = Assert.IsType<BuildResult.Built>(LotPackBuilder.Build(Pack, slot, Plans.Golden)).Level;

            Assert.Equal(LotSim.GreedyWinPerMille(Pack, slot, level), LotGateBots.Instance.WonPerMille(GatedBot.Greedy, Pack, slot, level));
        }

        [Fact]
        public void A_pack_built_from_a_gated_plan_holds_only_levels_whose_sim_figures_keep_their_gates()
        {
            LotContentPlan plan = Assert.IsType<LotPlanReadResult.Read>(LotPlanJson.Read(GatedPlan)).Plan;

            GradedLotPack pack = LotPackWriter.Build(Pack, plan, 6);
            SimPack sim = LotSim.Run(Pack, plan, LotSim.FirstSlots(6), new SimSettings(new WorkerCount(4), WithFailCauses: false));

            Assert.Equal(new GeneratorVersion(3), LotPackWriter.ContainerOf(pack).GeneratorVersion);
            Assert.Equal(pack.Levels.Select(level => level.Slot), sim.Simulated.Select(level => level.Slot));
            Assert.NotEmpty(sim.Simulated);
            foreach (SimSlot.Simulated level in sim.Simulated)
            {
                LotGates gates = plan.For(level.Slot).Gates;
                Assert.False(gates.FirstFailure(new SimFigures(level), Pack, level.Slot, level.Built).HasValue);
            }
        }

        [Fact]
        public void A_gated_pack_s_build_report_names_the_gates_that_refused_its_tries()
        {
            string impossible = GatedPlan.Replace("\"greedyAtMost\":700", "\"greedyAtMost\":0", StringComparison.Ordinal);
            LotContentPlan plan = Assert.IsType<LotPlanReadResult.Read>(LotPlanJson.Read(impossible)).Plan;

            GradedLotPack pack = LotPackWriter.Build(Pack, plan, 3);

            RejectedSlot rejected = Assert.Single(pack.Rejected);
            Assert.Equal((2, BuildFailure.GatesRejected), (rejected.Slot.Value, rejected.Rejection.Reason));
            Assert.Equal(40, rejected.Rejection.GeneratorTries.Count);
            Assert.Contains(TryFailure.GreedyAboveCap, rejected.Rejection.GeneratorTries);
        }

        /// <summary>A simulated level's figures, as the gates read them: each profile's Won per mille from its sim runs.</summary>
        private sealed class SimFigures : ILotGateBots
        {
            private readonly SimSlot.Simulated _level;

            public SimFigures(SimSlot.Simulated level) => _level = level;

            public PerMille WonPerMille(GatedBot bot, PackId pack, LevelIndex slot, BuiltLevel level) =>
                _level.Profiles.Single(profile => profile.Profile.Id == LotGateBots.ProfileOf(bot).Id).WonPerMille;
        }
    }
}
