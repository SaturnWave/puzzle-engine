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
    /// codes. 2 for bad arguments and an output folder it cannot make; 0 when the engineering gate passes.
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
            Assert.Contains("PuzzleCore.Cli bench <benchCount> <gateCount> [outDir]", missingCount.Output, StringComparison.Ordinal);
            Assert.Equal((2, "usage: bench <benchCount> <gateCount> [outDir] [--plan <plan.json>]\n"), (badCount.ExitCode, badCount.Output));
            Assert.Equal((2, "usage: bench <benchCount> <gateCount> [outDir] [--plan <plan.json>]\n"), (negativeCount.ExitCode, negativeCount.Output));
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
        public void A_short_bench_prints_every_check_and_the_gate_and_writes_its_files()
        {
            CliResult result = CliProcess.Run("bench", "4", "25", _folder);
            string[] lines = result.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries);

            Assert.Equal(0, result.ExitCode);
            Assert.StartsWith("bench bench-jam: 4 slots, built ", lines[0], StringComparison.Ordinal);
            Assert.StartsWith("fail positions: ", lines[1], StringComparison.Ordinal);
            Assert.StartsWith("check          samples", lines[2], StringComparison.Ordinal);
            Assert.Equal(LotBench.Checks.Select(LotBench.NameOf), lines.Skip(3).Take(6).Select(line => line.Split(' ')[0]));
            Assert.StartsWith("fail screen (near miss and rewind reach) on a phone 10 times slower: p95 ", lines[9], StringComparison.Ordinal);
            Assert.StartsWith("with the fail cause too: p95 ", lines[10], StringComparison.Ordinal);
            Assert.StartsWith("gate campaign-jam: 25 slots, built 25 (1 covered), ", lines[11], StringComparison.Ordinal);
            Assert.Equal("loader rejects 0, Multiple 0, other uniqueness answers 0, par paths that do not win 0, PeakPar mismatches 0", lines[12]);
            Assert.Equal("engineering gate: passed", lines[13]);
            Assert.Equal(14, lines.Length);

            string[] rows = File.ReadAllText(Path.Combine(_folder, LotBenchFiles.SamplesFileName), Encoding.UTF8).Split('\n', StringSplitOptions.RemoveEmptyEntries);
            Assert.Equal(LotBenchFiles.SamplesHeader, rows[0]);
            Assert.True(rows.Length > 4, "The samples file holds no rows.");
            Assert.NotEmpty(Directory.GetFiles(_folder, "*.pc-record.json"));
        }
    }
}
