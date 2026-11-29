using System;
using System.IO;
using System.Linq;
using PuzzleCore.Jam;
using PuzzleCore.Packs;
using PuzzleCore.Randomness;
using PuzzleCore.Tests.Support;
using Xunit;

namespace PuzzleCore.Tests.Gen
{
    /// <summary>
    /// The CLI's "--plan &lt;file&gt;" option (P10): gen, sim, rungs and bench build from the plan the file holds, a pack
    /// carries the plan's generator version, and a plan the CLI cannot use stops the command with exit code 2 and a line
    /// that says why. Without the option they build from the golden plan, which the commands' own tests check.
    /// </summary>
    public sealed class PlanOptionTests : IDisposable
    {
        /// <summary>Three slots of the golden plan's 5×5 board, under generator version 5: a finite plan.</summary>
        private const string ThreeSlots =
            "{\"format\":\"pc-lot-plan\",\"formatVersion\":1,\"generatorVersion\":5,\"triesPerSlot\":20,"
            + "\"boards\":[{\"name\":\"five\",\"width\":5,\"height\":5,\"colours\":3,\"sets\":3,\"bays\":5,\"minSlack\":1,\"maxSlack\":2,\"vanShare\":0,\"pillars\":0,\"minBlocked\":300}],"
            + "\"segments\":[{\"slots\":3,\"cycle\":[{\"board\":\"five\"}]}]}";

        private static readonly PackId Pack = PackId.Parse("plan-test").Or(default);

        private readonly string _folder = Path.Combine(Path.GetTempPath(), "puzzle-plan-cli-" + Guid.NewGuid().ToString("N"));

        public PlanOptionTests() => Directory.CreateDirectory(_folder);

        public void Dispose() => Directory.Delete(_folder, recursive: true);

        [Fact]
        public void Gen_builds_the_plan_s_slots_and_stamps_its_generator_version()
        {
            string plan = PlanFile(ThreeSlots);
            string output = Path.Combine(_folder, "out");

            CliResult result = CliProcess.Run("gen", "plan-test", "3", output, "--plan", plan);

            Assert.Equal(0, result.ExitCode);
            PackFile pack = Assert.IsType<PackReadResult.Read>(PackJson.Read(File.ReadAllText(Path.Combine(output, "plan-test.pack.json")))).File;
            LotContentPlan read = Assert.IsType<LotPlanReadResult.Read>(LotPlanJson.Read(ThreeSlots)).Plan;
            Assert.Equal(new GeneratorVersion(5), pack.GeneratorVersion);
            Assert.Equal(
                LotPackSequence.First(Pack, read, 3).Select(slot => LotText.Write(Assert.IsType<BuildResult.Built>(slot.Result).Level.Level)),
                pack.Levels.Select(level => level.Text));
        }

        [Fact]
        public void The_option_may_come_anywhere_after_the_command()
        {
            string plan = PlanFile(ThreeSlots);

            CliResult early = CliProcess.Run("gen", "--plan", plan, "plan-test", "1");
            CliResult late = CliProcess.Run("gen", "plan-test", "1", "--plan", plan);

            Assert.Equal((0, 0), (early.ExitCode, late.ExitCode));
            Assert.Equal(FirstLine(late.Output), FirstLine(early.Output));
        }

        [Fact]
        public void A_count_past_the_plan_s_end_is_refused_by_every_command()
        {
            string plan = PlanFile(ThreeSlots);

            Assert.Equal((2, "the plan has 3 slots\n"), Pair(CliProcess.Run("gen", "plan-test", "4", "--plan", plan)));
            Assert.Equal((2, "the plan has 3 slots\n"), Pair(CliProcess.Run("sim", "plan-test", "4", "--plan", plan)));
            Assert.Equal((2, "the plan has 3 slots\n"), Pair(CliProcess.Run("rungs", "plan-test", "1", "4", "--plan", plan)));
            Assert.Equal((2, "the plan has 3 slots\n"), Pair(CliProcess.Run("bench", "0", "4", "--plan", plan)));
        }

        [Fact]
        public void Sim_rungs_and_bench_build_from_the_plan()
        {
            string plan = PlanFile(ThreeSlots);

            CliResult sim = CliProcess.Run("sim", "plan-test", "3", "--plan", plan);
            CliResult rungs = CliProcess.Run("rungs", "plan-test", "1", "3", "--plan", plan);
            CliResult bench = CliProcess.Run("bench", "0", "3", "--plan", plan);

            Assert.Equal(0, sim.ExitCode);
            Assert.StartsWith("   0  --  Greedy=", sim.Output, StringComparison.Ordinal);
            Assert.Contains("\nsimulated 3/3, ", sim.Output, StringComparison.Ordinal);
            Assert.Equal(0, rungs.ExitCode);
            Assert.Single(rungs.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries));
            Assert.Contains("\ngate campaign-jam: built 3 of 3 slots (0 covered), ", bench.Output, StringComparison.Ordinal);
        }

        [Fact]
        public void Bench_builds_its_gate_run_from_the_plan_with_its_bot_gates()
        {
            // Greedy wins this plan's 5x5 levels in most of its runs, so a cap of 0 refuses every try: no level is built,
            // where the golden plan's first three slots build three.
            string plan = PlanFile(ThreeSlots.Replace("{\"board\":\"five\"}", "{\"board\":\"five\",\"gates\":{\"greedyAtMost\":0}}", StringComparison.Ordinal));

            CliResult bench = CliProcess.Run("bench", "0", "3", "--plan", plan);

            Assert.Equal(1, bench.ExitCode);
            Assert.Contains("\ngate campaign-jam: built 0 of 3 slots (0 covered), ", bench.Output, StringComparison.Ordinal);
        }

        [Fact]
        public void Bench_takes_each_gate_run_slots_kind_from_the_plan_for_the_greybox_estimate()
        {
            // Slot 0 is covered in this plan and plain in the golden plan, and the estimate needs a covered and a plain level.
            string plan = PlanFile(
                "{\"format\":\"pc-lot-plan\",\"formatVersion\":1,\"generatorVersion\":5,\"triesPerSlot\":20,"
                + "\"boards\":[{\"name\":\"seven\",\"width\":7,\"height\":7,\"colours\":4,\"sets\":5,\"bays\":5,\"minSlack\":0,\"maxSlack\":1,\"vanShare\":200,\"pillars\":2,\"minBlocked\":500},"
                + "{\"name\":\"five\",\"width\":5,\"height\":5,\"colours\":3,\"sets\":3,\"bays\":5,\"minSlack\":1,\"maxSlack\":2,\"vanShare\":0,\"pillars\":0,\"minBlocked\":300}],"
                + "\"segments\":[{\"slots\":2,\"cycle\":[{\"board\":\"seven\",\"covers\":{\"count\":2,\"rung\":\"D1\",\"tags\":[\"Not\",\"Ahead\",\"Touch\"]}},{\"board\":\"five\"}]}]}");

            CliResult bench = CliProcess.Run("bench", "0", "2", "--plan", plan);

            Assert.Contains("\ngate campaign-jam: built 2 of 2 slots (1 covered), ", bench.Output, StringComparison.Ordinal);
            Assert.Contains("; a covered level ", bench.Output, StringComparison.Ordinal);
        }

        [Fact]
        public void A_plan_file_that_cannot_be_read_says_so()
        {
            string missing = Path.Combine(_folder, "missing.plan.json");

            CliResult result = CliProcess.Run("gen", "plan-test", "1", "--plan", missing);

            Assert.Equal(2, result.ExitCode);
            Assert.StartsWith("cannot read the plan " + missing + ": ", result.Output, StringComparison.Ordinal);
            Assert.Single(result.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries));
        }

        [Fact]
        public void An_invalid_plan_lists_each_problem_with_its_path()
        {
            string plan = PlanFile(ThreeSlots.Replace("\"width\":5", "\"width\":9", StringComparison.Ordinal).Replace("\"slots\":3", "\"slots\":0", StringComparison.Ordinal));

            CliResult result = CliProcess.Run("sim", "plan-test", "1", "--plan", plan);

            Assert.Equal(2, result.ExitCode);
            Assert.Equal(
                "the plan " + plan + " is not valid:\n  $.boards[0].width: 9 is outside 5..8\n  $.segments[0].slots: 0 is outside 1..100000\n",
                result.Output);
        }

        [Fact]
        public void A_plan_of_another_format_version_says_so()
        {
            string plan = PlanFile(ThreeSlots.Replace("\"formatVersion\":1", "\"formatVersion\":2", StringComparison.Ordinal));

            Assert.Equal((2, "the plan " + plan + " has a format version this engine does not read\n"), Pair(CliProcess.Run("gen", "plan-test", "1", "--plan", plan)));
        }

        [Theory]
        [InlineData("gen", "plan-test", "1", "--plan")]
        [InlineData("gen", "plan-test", "1", "--plan", "a.json", "--plan", "b.json")]
        [InlineData("sim", "--plan", "--plan", "plan-test", "1")]
        [InlineData("rungs", "plan-test", "1", "--plan", "a.json")]
        public void A_malformed_option_or_a_missing_argument_is_a_usage_error(params string[] arguments)
        {
            CliResult result = CliProcess.Run(arguments);

            Assert.Equal(2, result.ExitCode);
            Assert.StartsWith("usage:\n", result.Output, StringComparison.Ordinal);
            Assert.Contains("  PuzzleCore.Cli gen <packId> <count> [outDir] [--plan <plan.json>]\n", result.Output, StringComparison.Ordinal);
        }

        private static (int, string) Pair(CliResult result) => (result.ExitCode, result.Output);

        private static string FirstLine(string output) => output.Substring(0, output.IndexOf('\n', StringComparison.Ordinal));

        private string PlanFile(string text)
        {
            string path = Path.Combine(_folder, Guid.NewGuid().ToString("N") + ".plan.json");
            File.WriteAllText(path, text);
            return path;
        }
    }
}
