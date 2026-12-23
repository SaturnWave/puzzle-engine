using System;
using System.IO;
using System.Linq;
using System.Text;
using PuzzleCore.Gen;
using PuzzleCore.Randomness;
using PuzzleCore.Tests.Support;
using Xunit;

namespace PuzzleCore.Tests.Gen
{
    /// <summary>
    /// The sim command as a user runs it (Q84): the built CLI in its own process, its routing, its lines and its exit
    /// codes. 2 for bad arguments and an output folder it cannot make; 0 for a finished run.
    /// </summary>
    public sealed class SimCommandTests
    {
        [Fact]
        public void Bad_arguments_exit_2_with_the_usage()
        {
            CliResult missingCount = CliProcess.Run("sim", "campaign-jam");
            CliResult badCount = CliProcess.Run("sim", "campaign-jam", "many");
            CliResult badPack = CliProcess.Run("sim", "Campaign Jam", "1");

            Assert.Equal(2, missingCount.ExitCode);
            Assert.Contains("PuzzleCore.Cli sim <packId> <count> [outDir]", missingCount.Output, StringComparison.Ordinal);
            Assert.Equal((2, "usage: sim <packId> <count> [outDir] [--plan <plan.json>]\n"), (badCount.ExitCode, badCount.Output));
            Assert.Equal((2, "usage: sim <packId> <count> [outDir] [--plan <plan.json>]\n"), (badPack.ExitCode, badPack.Output));
        }

        [Fact]
        public void An_output_folder_that_cannot_be_made_exits_2_before_any_slot_is_played()
        {
            // A file where the folder should be: the folder cannot be made, and sim says so before it plays anything.
            string file = Path.Combine(Path.GetTempPath(), "puzzle-sim-cli-" + Guid.NewGuid().ToString("N") + ".txt");
            File.WriteAllText(file, "not a folder");
            try
            {
                CliResult result = CliProcess.Run("sim", "campaign-jam", "1", file);

                Assert.Equal(2, result.ExitCode);
                Assert.StartsWith("cannot use the output folder " + file + ": ", result.Output, StringComparison.Ordinal);
                Assert.Single(result.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries));
            }
            finally
            {
                File.Delete(file);
            }
        }

        [Fact]
        public void Sim_with_a_greybox_plan_plays_both_forms_as_the_odds_do_and_writes_each_forms_reports()
        {
            string folder = Path.Combine(Path.GetTempPath(), "puzzle-sim-greybox-" + Guid.NewGuid().ToString("N"));
            string directory = Path.Combine(folder, "out");
            Directory.CreateDirectory(folder);
            try
            {
                string plan = Path.Combine(folder, "cut.plan.json");
                File.WriteAllText(plan, CutGreybox.FirstCoupleOnly());

                CliResult result = CliProcess.Run("sim", "greybox-cli", "13", directory, "--plan", plan);
                string[] lines = result.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries);

                Assert.Equal(0, result.ExitCode);
                Assert.Equal(29, lines.Length);
                Assert.Equal("form greybox-cli-a", lines[0]);
                Assert.Equal("form greybox-cli-b", lines[14]);
                Assert.All(lines.Skip(1).Take(13).Concat(lines.Skip(15).Take(13)), line => Assert.Matches("^ *[0-9]+  (--|D[1-3])  Greedy=[0-9]+  Planner1=[0-9]+  Planner3=[0-9]+  Expert=1000  p3", line));
                Assert.Matches("^simulated 13 levels of each form, greybox-cli-a and greybox-cli-b, [0-9]+ ms$", lines[28]);
                int records = 0;
                foreach (GreyboxForm form in GreyboxBuild.Forms)
                {
                    SimPack expected = CutGreybox.Sim(form);
                    Assert.Equal(LotSimCsv.Write(expected), File.ReadAllText(Path.Combine(directory, LotSimFiles.SimFileName(expected.Pack)), Encoding.UTF8));
                    Assert.Equal(LotSimCsv.WriteFails(expected), File.ReadAllText(Path.Combine(directory, LotSimFiles.FailsFileName(expected.Pack)), Encoding.UTF8));
                    records += expected.Simulated.Count(level => level.Profiles.Any(profile => profile.Profile.Id == PuzzleCore.Bot.BotProfileId.Planner3 && profile.Fails > 0));

                    // Every level's text, failed by Planner3 or not, so the bands command can tie the reports to the boards.
                    Assert.All(expected.Simulated, level => Assert.Equal(
                        PuzzleCore.Jam.LotText.Write(level.Built.Level),
                        File.ReadAllText(Path.Combine(directory, LotPackFiles.LevelFileName(level.Id)), Encoding.UTF8)));
                }

                Assert.Equal(records, Directory.GetFiles(directory, "*.pc-record.json").Length);
                Assert.Equal(26, Directory.GetFiles(directory, "*.pc-lot").Length);
            }
            finally
            {
                Directory.Delete(folder, recursive: true);
            }
        }

        [Fact]
        public void Every_level_gets_its_text_even_one_planner3_never_failed()
        {
            // The first level as if Planner3 had won every run: sim's records write no text for it, the level texts do.
            SimPack sim = CutGreybox.Sim(GreyboxForm.A);
            SimSlot.Simulated first = sim.Simulated.First();
            SimProfileRuns planner3 = first.Profiles.Single(profile => profile.Profile.Id == PuzzleCore.Bot.BotProfileId.Planner3);
            SimRun won = planner3.Runs.First(run => run.EndReason == PuzzleCore.Bot.BotEndReason.Won);
            SimProfileRuns allWon = planner3 with { Runs = ReadOnlyArray.CopyOf(planner3.Runs.Select(run => won with { Run = run.Run })) };
            SimSlot neverFailed = first with { Profiles = ReadOnlyArray.CopyOf(first.Profiles.Select(profile => ReferenceEquals(profile, planner3) ? allWon : profile)) };
            SimPack modified = sim with { Slots = ReadOnlyArray.CopyOf(sim.Slots.Select(slot => ReferenceEquals(slot, first) ? neverFailed : slot)) };
            string directory = Path.Combine(Path.GetTempPath(), "puzzle-sim-texts-" + Guid.NewGuid().ToString("N"));
            try
            {
                LotSimFiles.Write(modified, directory);
                bool recordWroteIt = File.Exists(Path.Combine(directory, LotPackFiles.LevelFileName(first.Id)));
                LotSimFiles.WriteLevelTexts(modified, directory);

                Assert.False(recordWroteIt);
                Assert.Equal(PuzzleCore.Jam.LotText.Write(first.Built.Level), File.ReadAllText(Path.Combine(directory, LotPackFiles.LevelFileName(first.Id)), Encoding.UTF8));
                Assert.Equal(CutGreybox.FormLength, Directory.GetFiles(directory, "*.pc-lot").Length);
            }
            finally
            {
                if (Directory.Exists(directory))
                {
                    Directory.Delete(directory, recursive: true);
                }
            }
        }

        [Fact]
        public void Sim_with_a_greybox_plan_and_a_smaller_count_plays_only_each_forms_first_levels()
        {
            string folder = Path.Combine(Path.GetTempPath(), "puzzle-sim-greybox-" + Guid.NewGuid().ToString("N"));
            string directory = Path.Combine(folder, "out");
            Directory.CreateDirectory(folder);
            try
            {
                string plan = Path.Combine(folder, "cut.plan.json");
                File.WriteAllText(plan, CutGreybox.FirstCoupleOnly());

                CliResult result = CliProcess.Run("sim", "greybox-cli", "5", directory, "--plan", plan);
                string[] lines = result.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries);

                Assert.Equal(0, result.ExitCode);
                Assert.Equal(13, lines.Length);
                Assert.Equal(new[] { "form greybox-cli-a", "form greybox-cli-b" }, new[] { lines[0], lines[6] });
                Assert.Matches("^simulated 5 levels of each form, greybox-cli-a and greybox-cli-b, [0-9]+ ms$", lines[12]);
                foreach (GreyboxForm form in GreyboxBuild.Forms)
                {
                    // A level's runs do not depend on how many levels sim plays: its first 5 levels' rows of the full run.
                    SimPack full = CutGreybox.Sim(form);
                    string[] fullRows = LotSimCsv.Write(full).Split('\n');
                    string expected = string.Join("\n", fullRows.Take(1 + (5 * 20))) + "\n";
                    Assert.Equal(expected, File.ReadAllText(Path.Combine(directory, LotSimFiles.SimFileName(full.Pack)), Encoding.UTF8));
                }

                Assert.Equal(10, Directory.GetFiles(directory, "*.pc-lot").Length);
            }
            finally
            {
                Directory.Delete(folder, recursive: true);
            }
        }

        [Fact]
        public void A_forms_levels_are_keyed_as_the_odds_key_them_so_sim_plays_the_runs_the_odds_count()
        {
            // The committed greybox: a few levels of each form, warm-up, covered and plain, against the odds' own runs.
            foreach (GreyboxForm form in GreyboxBuild.Forms)
            {
                SimBuild build = GreyboxSim.FormBuild(CommittedGreybox.Build, form, 13);
                ReadOnlyArray<LevelForOdds> odds = LotOdds.LevelsOf(CommittedGreybox.Build, form);
                Assert.Equal(CommittedGreybox.FormPack(form), build.Pack);
                for (int slot = 0; slot < 13; slot++)
                {
                    Assert.Equal(odds[slot].StreamPack, build.Pack);
                    Assert.Equal(odds[slot].Slot, build.Slots[slot]);
                    Assert.Equal(odds[slot].Id, build.Ids[slot]);
                    Assert.Same(odds[slot].Built, ((PuzzleCore.Jam.BuildResult.Built)build.Builds[slot]).Level);
                }
            }

            Assert.Empty(GreyboxSim.FormBuild(CommittedGreybox.Build, GreyboxForm.A, 0).Slots);
            Assert.Equal(91, GreyboxSim.FormBuild(CommittedGreybox.Build, GreyboxForm.B, 91).Slots.Count);
            Assert.Throws<ArgumentOutOfRangeException>(() => GreyboxSim.FormBuild(CommittedGreybox.Build, GreyboxForm.A, 92));
            Assert.Throws<ArgumentOutOfRangeException>(() => GreyboxSim.FormBuild(CommittedGreybox.Build, GreyboxForm.A, -1));
        }

        [Fact]
        public void Sim_refuses_a_count_past_the_forms_and_a_pack_id_too_long_for_them_before_it_builds()
        {
            string plan = RepositoryLayout.FullPath(CommittedGreybox.PlanPath);

            CliResult tooMany = CliProcess.Run("sim", "greybox-cli", "92", "--plan", plan);
            CliResult tooLong = CliProcess.Run("sim", new string('g', 58), "91", "--plan", plan);

            Assert.Equal((2, "the greybox plan's forms hold 91 levels each: sim plays at most that many of each\n"), (tooMany.ExitCode, tooMany.Output));
            Assert.Equal((2, "the pack id is too long: the forms' level ids {packId}-a-{slot:0000} have at most 64 characters\n"), (tooLong.ExitCode, tooLong.Output));
        }

        [Fact]
        public void Sim_with_a_greybox_plan_that_does_not_fit_its_build_exits_1()
        {
            // Gates that refuse any level Greedy ever wins or Planner3 ever loses leave couple 0 short of its three candidates.
            string folder = Path.Combine(Path.GetTempPath(), "puzzle-sim-misfit-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                string[] lines = CutGreybox.FirstCoupleOnly().Split('\n');
                int couple = Array.LastIndexOf(lines, "  ]") - 1;
                lines[couple] = System.Text.RegularExpressions.Regex.Replace(lines[couple], "\"gates\": \\{[^}]*\\}", "\"gates\": {\"greedyAtMost\": 0, \"planner3AtLeast\": 1000}");
                string plan = Path.Combine(folder, "misfit.plan.json");
                File.WriteAllText(plan, string.Join("\n", lines));

                CliResult result = CliProcess.Run("sim", "greybox-cli", "13", Path.Combine(folder, "out"), "--plan", plan);

                Assert.Equal((1, "the greybox plan does not fit the build under this pack id: run greybox for the slots to change\n"), (result.ExitCode, result.Output));
                Assert.Empty(Directory.GetFiles(Path.Combine(folder, "out")));
            }
            finally
            {
                Directory.Delete(folder, recursive: true);
            }
        }

        [Fact]
        public void Sim_prints_a_line_per_slot_and_writes_the_reports_it_plays()
        {
            string directory = Path.Combine(Path.GetTempPath(), "puzzle-sim-cli-" + Guid.NewGuid().ToString("N"));
            try
            {
                CliResult result = CliProcess.Run("sim", "campaign-jam", "1", directory);
                SimPack expected = LotSim.Run(PackId.Parse("campaign-jam").Or(default), Plans.Golden, LotSim.FirstSlots(1), new SimSettings(new WorkerCount(1), WithFailCauses: true));
                string[] lines = result.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries);

                Assert.Equal(0, result.ExitCode);
                Assert.Equal(2, lines.Length);
                Assert.StartsWith("   0  --  Greedy=", lines[0], StringComparison.Ordinal);
                Assert.StartsWith("simulated 1/1, ", lines[1], StringComparison.Ordinal);
                Assert.Equal(LotSimCsv.Write(expected), File.ReadAllText(Path.Combine(directory, "campaign-jam.sim.csv"), Encoding.UTF8));
                Assert.Equal(LotSimCsv.WriteFails(expected), File.ReadAllText(Path.Combine(directory, "campaign-jam.sim-fails.csv"), Encoding.UTF8));
            }
            finally
            {
                if (Directory.Exists(directory))
                {
                    Directory.Delete(directory, recursive: true);
                }
            }
        }
    }
}
