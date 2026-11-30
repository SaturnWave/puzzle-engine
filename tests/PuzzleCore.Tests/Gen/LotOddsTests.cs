using System;
using System.IO;
using System.Linq;
using System.Text;
using PuzzleCore.Bot;
using PuzzleCore.Bot.Jam;
using PuzzleCore.Gen;
using PuzzleCore.Jam;
using PuzzleCore.Play;
using PuzzleCore.Randomness;
using PuzzleCore.Records;
using PuzzleCore.Rules;
using PuzzleCore.Search;
using PuzzleCore.Tests.Bot;
using PuzzleCore.Tests.Support;
using Xunit;

namespace PuzzleCore.Tests.Gen
{
    /// <summary>
    /// The bots' odds for the economy simulator (P14 item 3): the star rule, the odds against sim's own runs, the committed
    /// odds files against what the bots give now, and the odds command.
    /// </summary>
    public sealed class LotOddsTests
    {
        // Calibration slots under the golden plan: plain (0, 3), rejected (62), covered at D1, D2 and D3 (24, 44, 64).
        private static readonly LevelIndex[] Sample = { new(0), new(3), new(62), new(24), new(44), new(64) };

        private static readonly Lazy<SimBuild> SampleBuild = new(() => LotSim.Build(CampaignLevels.Pack, Plans.Golden, Sample));

        [Theory]
        [InlineData(3, 3, WinStars.Three)]
        [InlineData(4, 3, WinStars.Two)]
        [InlineData(5, 3, WinStars.One)]
        [InlineData(8, 3, WinStars.One)]
        public void A_wins_stars_follow_its_peak_against_par(int peak, int peakPar, WinStars stars)
        {
            Assert.Equal(stars, LotStars.Of(new CapacityCount(peak), new CapacityCount(peakPar)));
        }

        [Fact]
        public void A_peak_below_par_is_an_engine_fault()
        {
            Assert.Throws<InvalidOperationException>(() => LotStars.Of(new CapacityCount(2), new CapacityCount(3)));
        }

        [Fact]
        public void The_odds_number_a_packs_built_levels_in_play_order_and_leave_rejected_slots_out()
        {
            ReadOnlyArray<LevelOdds> odds = LotOdds.Of(LotOdds.LevelsOf(SampleBuild.Value), new WorkerCount(4));

            Assert.Equal(new[] { 1, 2, 3, 4, 5 }, odds.Select(level => level.Number));
            Assert.Equal(new[] { 0, 3, 24, 44, 64 }, odds.Select(level => level.Slot.Value));
            Assert.Equal(new[] { LevelKind.Plan, LevelKind.Plan, LevelKind.Think, LevelKind.Think, LevelKind.Think }, odds.Select(level => level.Kind));
            Assert.All(odds, level => Assert.Equal(LevelId.For(CampaignLevels.Pack, level.Slot).Or(default), level.Id));
            Assert.All(odds, level => Assert.Equal(new[] { "Greedy", "Planner1", "Planner3" }, level.Profiles.Select(profile => profile.Profile.Name)));
        }

        [Fact]
        public void The_odds_count_sims_own_runs_their_stars_near_misses_and_winnable_rewinds()
        {
            SimBuild build = SampleBuild.Value;
            ReadOnlyArray<LevelOdds> odds = LotOdds.Of(LotOdds.LevelsOf(build), new WorkerCount(4));
            var phoneBudget = new SimSettings(new WorkerCount(1), WithFailCauses: false) { NearMissBudget = LotBudgets.NearMiss };
            foreach (LevelOdds level in odds)
            {
                BuiltLevel built = ((BuildResult.Built)build.Builds[Array.IndexOf(Sample, level.Slot)]).Level;
                Assert.Equal(built.Slack, level.Slack);
                foreach (ProfileOdds profile in level.Profiles)
                {
                    SimProfileRuns runs = LotSim.PlayProfile(build.Pack, level.Slot, built, profile.Profile, phoneBudget);
                    var won = runs.Runs.Where(run => run.EndReason == BotEndReason.Won).ToList();
                    var failed = runs.Runs.Where(run => run.Failed).ToList();

                    Assert.Equal(won.Count, profile.Won);
                    Assert.Equal(won.Count(run => StarsOf(built, run) == WinStars.Three), profile.WonThreeStars);
                    Assert.Equal(won.Count(run => StarsOf(built, run) == WinStars.Two), profile.WonTwoStars);
                    Assert.Equal(failed.Count, profile.Fails);
                    Assert.Equal(runs.NearMisses, profile.NearMissYes);
                    Assert.Equal(failed.Count(run => RewindReachOf(built, run) == RewindReach.Winnable), profile.RewindWinnable);
                }
            }
        }

        [Fact]
        public void One_worker_and_four_give_the_same_odds()
        {
            ReadOnlyArray<LevelForOdds> levels = LotOdds.LevelsOf(SampleBuild.Value);

            Assert.Equal(LotOddsCsv.Write(LotOdds.Of(levels, new WorkerCount(1))), LotOddsCsv.Write(LotOdds.Of(levels, new WorkerCount(4))));
        }

        [Fact]
        public void The_committed_greybox_odds_are_what_the_bots_give_on_the_forms_now()
        {
            foreach (GreyboxForm form in GreyboxBuild.Forms)
            {
                ReadOnlyArray<LevelOdds> odds = LotOdds.Of(LotOdds.LevelsOf(CommittedGreybox.Build, form), WorkerCount.EveryProcessor);

                Assert.Equal(Committed(LotOddsCsv.FileName(CommittedGreybox.FormPack(form))), LotOddsCsv.Write(odds));
            }
        }

        [Fact]
        public void The_committed_campaign_odds_open_with_what_the_bots_give_on_its_first_levels_now()
        {
            // The whole campaign takes minutes; its first slots are checked here, and the gate rebuilds the whole file.
            PackId pack = PackId.Parse("campaign-jam").Or(default);
            ReadOnlyArray<LevelOdds> odds = LotOdds.Of(LotOdds.LevelsOf(LotSim.Build(pack, Plans.Campaign, LotSim.FirstSlots(14))), WorkerCount.EveryProcessor);
            string expected = LotOddsCsv.Write(odds);

            Assert.StartsWith(expected, Committed("campaign-jam.odds.csv"), StringComparison.Ordinal);
        }

        [Fact]
        public void The_odds_command_writes_the_odds_of_a_plans_every_slot()
        {
            string folder = Path.Combine(Path.GetTempPath(), "puzzle-odds-cli-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                string plan = Path.Combine(folder, "three.plan.json");
                File.WriteAllText(plan, ThreeSlotPlan);
                CliResult result = CliProcess.Run("odds", "odds-test", folder, "--plan", plan);
                LotContentPlan read = ((LotPlanReadResult.Read)LotPlanJson.Read(ThreeSlotPlan)).Plan;
                PackId pack = PackId.Parse("odds-test").Or(default);
                string expected = LotOddsCsv.Write(LotOdds.Of(LotOdds.LevelsOf(LotSim.Build(pack, read, LotSim.FirstSlots(3))), new WorkerCount(1)));
                string[] lines = result.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries);

                Assert.Equal(0, result.ExitCode);
                Assert.Equal(4, lines.Length);
                Assert.StartsWith("   1  odds-test-0000  Plan  Greedy=", lines[0], StringComparison.Ordinal);
                Assert.StartsWith("wrote ", lines[3], StringComparison.Ordinal);
                Assert.Equal(expected, File.ReadAllText(Path.Combine(folder, "odds-test.odds.csv"), Encoding.UTF8));
            }
            finally
            {
                Directory.Delete(folder, recursive: true);
            }
        }

        [Fact]
        public void The_odds_command_refuses_bad_arguments_and_a_plan_without_an_end_before_any_bot_plays()
        {
            string folder = Path.Combine(Path.GetTempPath(), "puzzle-odds-cli-" + Guid.NewGuid().ToString("N"));
            try
            {
                CliResult missing = CliProcess.Run("odds", "odds-test");
                CliResult badPack = CliProcess.Run("odds", "Odds Test", folder);
                CliResult endless = CliProcess.Run("odds", "odds-test", folder);

                Assert.Equal(2, missing.ExitCode);
                Assert.Contains("PuzzleCore.Cli odds <packId> <outDir>", missing.Output, StringComparison.Ordinal);
                Assert.Equal((2, "usage: odds <packId> <outDir> [--plan <plan.json>]\n"), (badPack.ExitCode, badPack.Output));
                Assert.Equal(2, endless.ExitCode);
                Assert.StartsWith("the plan runs on without end", endless.Output, StringComparison.Ordinal);
            }
            finally
            {
                if (Directory.Exists(folder))
                {
                    Directory.Delete(folder, recursive: true);
                }
            }
        }

        private const string ThreeSlotPlan =
            "{ \"format\": \"pc-lot-plan\", \"formatVersion\": 1, \"generatorVersion\": 1, \"triesPerSlot\": 20,\n"
            + "  \"boards\": [ { \"name\": \"five\", \"width\": 5, \"height\": 5, \"colours\": 3, \"sets\": 3, \"bays\": 5, \"minSlack\": 1, \"maxSlack\": 2,\n"
            + "    \"vanShare\": 0, \"pillars\": 0, \"minBlocked\": 300 } ],\n"
            + "  \"segments\": [ { \"slots\": 3, \"cycle\": [ { \"board\": \"five\" } ] } ] }\n";

        private static WinStars StarsOf(BuiltLevel built, SimRun run) =>
            LotStars.Of(new CapacityCount(LotSolver.PeakOf(built.Level, run.Moves)), built.PeakPar);

        /// <summary>The run's rewind reach, from an attempt that replays its moves: a path apart from the one the odds take.</summary>
        private static RewindReach RewindReachOf(BuiltLevel built, SimRun run)
        {
            var attempt = new Attempt<LotState, Exit, ExitRejection>(new JamRules(built.Level), LotState.Start(built.Level), PlayMode.Campaign);
            foreach (Exit move in run.Moves)
            {
                attempt.Move(move);
            }

            return FailAnalysis.RewindReachOf(attempt, new LotPositionSolver(built.Level), LotBudgets.RewindReach);
        }

        private static string Committed(string file) => File.ReadAllText(RepositoryLayout.FullPath("packs/jam/economy/" + file), Encoding.UTF8);
    }
}
