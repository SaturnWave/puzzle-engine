using System;
using System.Linq;
using PuzzleCore.Tests.Support;
using Xunit;

namespace PuzzleCore.Tests.Gen
{
    /// <summary>
    /// The CLI's routing, demo and rungs as a user runs them (P9's CLI tests): the built CLI in its own process. gen, sim,
    /// bench, validate and replay have their own command tests.
    /// </summary>
    public sealed class CliCommandTests
    {
        [Fact]
        public void An_unknown_command_exits_2_with_the_usage_of_every_command()
        {
            CliResult none = CliProcess.Run();
            CliResult unknown = CliProcess.Run("solve", "campaign-jam");

            Assert.Equal(2, none.ExitCode);
            Assert.Equal(none, unknown);
            Assert.Equal(
                new[] { "demo", "replay", "validate", "gen", "sim", "rungs", "bench", "greybox", "odds", "econ", "bands" },
                none.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries).Skip(1).Select(line => line.Trim().Split(' ')[1]));
        }

        [Fact]
        public void The_demo_plays_the_six_by_six_board_to_a_win_and_quits()
        {
            CliResult result = CliProcess.RunWithInput("0\n3\n4\n2\n8\n5\n1\n6\n7\nq\n", "demo");

            Assert.Equal(0, result.ExitCode);
            Assert.StartsWith("Covered Lot demo. Tap a vehicle by its number. r = restart, q = quit.\n", result.Output, StringComparison.Ordinal);
            Assert.Contains("Lot cleared. Most bays used: 3 (par 3).\n", result.Output, StringComparison.Ordinal);
        }

        [Fact]
        public void The_demo_explains_input_it_cannot_read_and_ends_with_its_input()
        {
            CliResult result = CliProcess.RunWithInput("x\n99\nr\n", "demo");

            Assert.Equal(0, result.ExitCode);
            Assert.Equal(2, CountOf("Type a piece number, r or q.\n", result.Output));
            Assert.DoesNotContain("Lot cleared", result.Output, StringComparison.Ordinal);
        }

        [Fact]
        public void Rungs_prints_each_covered_slot_and_each_rungs_build_rate()
        {
            // Slots 0 to 24 of rung-sample-00 hold one covered slot, 24, planned at D1.
            CliResult result = CliProcess.Run("rungs", "rung-sample", "1", "25");
            string[] lines = result.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries);

            Assert.Equal(0, result.ExitCode);
            Assert.Equal(3, lines.Length);
            Assert.StartsWith("rung-sample-00 0024 plan=D1 ", lines[0], StringComparison.Ordinal);
            Assert.Equal("D1: planned 1, built 1, plain rejected 0, cover rejected 0, gates rejected 0, rate 1000 per mille (covering alone: 1000 per mille)", lines[1]);
            Assert.EndsWith(" ms", lines[2], StringComparison.Ordinal);
        }

        [Fact]
        public void A_rung_whose_every_slot_was_plain_rejected_has_no_covering_rate_and_fails_its_build_rate()
        {
            // probe4-00's slot 24, its only covered slot below 25, is rejected by the plain generator: nothing was covered.
            CliResult result = CliProcess.Run("rungs", "probe4", "1", "25");
            string[] lines = result.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries);

            Assert.Equal(1, result.ExitCode);
            Assert.Equal("probe4-00 0024 plan=D1 REJECTED PlainRejected", lines[0]);
            Assert.Equal("D1: planned 1, built 0, plain rejected 1, cover rejected 0, gates rejected 0, rate 0 per mille (covering alone: none covered)", lines[1]);
        }

        [Fact]
        public void Rungs_with_bad_arguments_exits_2_with_its_usage()
        {
            const string Usage = "usage: rungs <packPrefix> <packCount 1-100> <slotCount> [--plan <plan.json>]\n";

            Assert.Equal((2, Usage), Pair(CliProcess.Run("rungs", "rung-sample", "0", "25")));
            Assert.Equal((2, Usage), Pair(CliProcess.Run("rungs", "rung-sample", "101", "25")));
            Assert.Equal((2, Usage), Pair(CliProcess.Run("rungs", "rung-sample", "1", "many")));
            Assert.Equal((2, "not a pack id: Rung Sample-00\n"), Pair(CliProcess.Run("rungs", "Rung Sample", "1", "25")));
        }

        private static (int, string) Pair(CliResult result) => (result.ExitCode, result.Output);

        private static int CountOf(string part, string text)
        {
            int count = 0;
            for (int at = text.IndexOf(part, StringComparison.Ordinal); at >= 0; at = text.IndexOf(part, at + part.Length, StringComparison.Ordinal))
            {
                count++;
            }

            return count;
        }
    }
}
