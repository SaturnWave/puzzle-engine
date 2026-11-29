using System;
using System.IO;
using System.Linq;
using System.Text;
using PuzzleCore.Gen;
using PuzzleCore.Tests.Support;
using Xunit;

namespace PuzzleCore.Tests.Gen
{
    /// <summary>
    /// The bench command as a user runs it (P9): the built CLI in its own process, its lines, its files and its exit
    /// codes: 2 for bad arguments and an output folder it cannot make, 1 for a run too small to judge. A passing gate's exit
    /// 0 needs the full run (about two minutes in Release), so the suite does not run it; the gate records in HANDOFF do.
    /// </summary>
    public sealed class BenchCommandTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "puzzle-bench-cli-" + Guid.NewGuid().ToString("N"));

        public void Dispose()
        {
            if (Directory.Exists(_folder))
            {
                Directory.Delete(_folder, recursive: true);
            }
        }

        [Fact]
        public void Bad_arguments_exit_2_with_the_usage()
        {
            CliResult missingCount = CliProcess.Run("bench", "4");
            CliResult badCount = CliProcess.Run("bench", "many", "4");
            CliResult negativeCount = CliProcess.Run("bench", "4", "-1");

            Assert.Equal(2, missingCount.ExitCode);
            Assert.Contains("PuzzleCore.Cli bench <benchCount> <gateLevels> [outDir] [--plan <plan.json>]", missingCount.Output, StringComparison.Ordinal);
            Assert.Equal((2, "usage: bench <benchCount> <gateLevels> [outDir] [--plan <plan.json>]\n"), (badCount.ExitCode, badCount.Output));
            Assert.Equal((2, "usage: bench <benchCount> <gateLevels> [outDir] [--plan <plan.json>]\n"), (negativeCount.ExitCode, negativeCount.Output));
        }

        [Fact]
        public void An_output_folder_that_cannot_be_made_exits_2_before_the_bench_runs()
        {
            // A file where the folder should be: the folder cannot be made, and bench says so before it builds anything.
            File.WriteAllText(_folder, "not a folder");
            try
            {
                CliResult result = CliProcess.Run("bench", "2", "2", _folder);

                Assert.Equal(2, result.ExitCode);
                Assert.StartsWith("cannot use the output folder " + _folder + ": ", result.Output, StringComparison.Ordinal);
                Assert.Single(result.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries));
            }
            finally
            {
                File.Delete(_folder);
            }
        }

        [Fact]
        public void A_short_bench_prints_every_check_and_the_gate_and_is_too_small_to_judge_the_gate()
        {
            CliResult result = CliProcess.Run("bench", "4", "25", _folder);
            string[] lines = result.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries);

            Assert.Equal(1, result.ExitCode);
            Assert.StartsWith("bench bench-jam: 4 slots, built ", lines[0], StringComparison.Ordinal);
            Assert.EndsWith(" build)", lines[0], StringComparison.Ordinal);
            Assert.StartsWith("builder at the caps: ", lines[1], StringComparison.Ordinal);
            Assert.StartsWith("fail positions: ", lines[2], StringComparison.Ordinal);
            Assert.StartsWith("check          samples", lines[3], StringComparison.Ordinal);
            Assert.Equal(LotBench.Checks.Select(LotBench.NameOf), lines.Skip(4).Take(6).Select(line => line.Split(' ')[0]));
            Assert.StartsWith("fail screen on a phone 10 times slower: p95 ", lines[10], StringComparison.Ordinal);
            Assert.StartsWith("rewind fallback: needed at 0 of ", lines[11], StringComparison.Ordinal);
            Assert.StartsWith("gate campaign-jam: built 25 of 25 slots (1 covered), ", lines[12], StringComparison.Ordinal);
            Assert.Contains(" ms, so the greybox pack's 40 + 40 levels in about ", lines[12], StringComparison.Ordinal);

            // Loose bounds that no stall reaches, but a clock that never ran or never stopped does. Each of the 12 fail screens
            // is timed as the fastest of three runs, and each of its solves allocates a table of about 256 KB, so its p95 on the
            // phone prints at least 0.1 ms; and a covered level takes some time to build.
            Assert.InRange(Milliseconds(lines[10], "p95 "), 0.1, 10_000.0);
            Assert.InRange(Milliseconds(lines[10], "with the fail cause too: p95 "), 0.1, 10_000.0);
            Assert.True(Milliseconds(lines[12], "a covered level ") > 0.0, "The covered level's build time is not measured: " + lines[12]);
            Assert.StartsWith(
                "loader rejects 0, Multiple 0, other uniqueness answers 0, wrong answers 0, par paths that do not win 0, PeakPar mismatches 0; builder: ",
                lines[13], StringComparison.Ordinal);

            // Too small to judge whatever the times say: a stall on a loaded machine can still add a timing failure, so the
            // verdict may be "failed", but it always names what the run lacks.
            Assert.Matches("^engineering gate: (not judged|failed): ", lines[14]);
            Assert.Contains("the gate run built 25 levels, under 1000", lines[14], StringComparison.Ordinal);
            Assert.Equal(15, lines.Length);

            string[] rows = File.ReadAllText(Path.Combine(_folder, LotBenchFiles.SamplesFileName), Encoding.UTF8).Split('\n', StringSplitOptions.RemoveEmptyEntries);
            Assert.Equal(LotBenchFiles.SamplesHeader, rows[0]);
            Assert.True(rows.Length > 4, "The samples file holds no rows.");
            Assert.NotEmpty(Directory.GetFiles(_folder, "*.pc-record.json"));
        }

        /// <summary>The number of milliseconds printed right after <paramref name="label"/>, as in "p95 2.3 ms".</summary>
        private static double Milliseconds(string line, string label)
        {
            int start = line.IndexOf(label, StringComparison.Ordinal) + label.Length;
            int end = line.IndexOf(" ms", start, StringComparison.Ordinal);
            return double.Parse(line.AsSpan(start, end - start), System.Globalization.CultureInfo.InvariantCulture);
        }
    }
}
