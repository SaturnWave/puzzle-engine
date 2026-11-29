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
    /// The gen command as a user runs it: the pack and its reports written into the output folder (P7), a rejected slot
    /// listed in the build report and exit code 1.
    /// </summary>
    public sealed class GenCommandTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "puzzle-gen-cli-" + Guid.NewGuid().ToString("N"));

        public void Dispose()
        {
            if (Directory.Exists(_folder))
            {
                Directory.Delete(_folder, recursive: true);
            }
        }

        [Fact]
        public void A_rejected_slot_is_listed_in_the_build_report_and_left_out_of_the_pack()
        {
            // rung-sample-01's slot 39 is rejected by the plain generator.
            CliResult result = CliProcess.Run("gen", "rung-sample-01", "40", _folder);

            Assert.Equal(1, result.ExitCode);
            Assert.Contains("\n  39  REJECTED  PlainRejected\nbuilt 39/40, ", result.Output, StringComparison.Ordinal);
            PackFile pack = Assert.IsType<PackReadResult.Read>(PackJson.Read(File.ReadAllText(Path.Combine(_folder, "rung-sample-01.pack.json")))).File;
            Assert.Equal(Enumerable.Range(0, 39), pack.Levels.Select(level => level.Slot.Value));
            string[] report = File.ReadAllText(Path.Combine(_folder, "rung-sample-01.build.csv")).Split('\n', StringSplitOptions.RemoveEmptyEntries);
            Assert.Equal(2, report.Length);
            Assert.StartsWith("rung-sample-01-0039,39,PlainRejected,", report[1], StringComparison.Ordinal);
        }

        [Fact]
        public void Gen_with_an_output_folder_writes_the_pack_and_its_reports()
        {
            CliResult result = CliProcess.Run("gen", "campaign-jam", "1", _folder);

            Assert.Equal(0, result.ExitCode);
            Assert.StartsWith("   0  5x5  n=9  bays=5  ", result.Output, StringComparison.Ordinal);
            Assert.Contains("\nbuilt 1/1, ", result.Output, StringComparison.Ordinal);
            Assert.Equal(
                new[]
                {
                    "campaign-jam-0000.pc-lot", "campaign-jam.build.csv", "campaign-jam.grades.csv", "campaign-jam.pack.json",
                    "campaign-jam.presentation.json",
                },
                Directory.GetFiles(_folder).Select(path => Path.GetFileName(path)).OrderBy(name => name, StringComparer.Ordinal));
            PackFile pack = Assert.IsType<PackReadResult.Read>(PackJson.Read(File.ReadAllText(Path.Combine(_folder, "campaign-jam.pack.json")))).File;
            PackLevel level = Assert.Single(pack.Levels);
            Assert.Equal(File.ReadAllText(Path.Combine(_folder, "campaign-jam-0000.pc-lot")), level.Text);
            Assert.Equal(LotText.Write(Assert.IsType<BuildResult.Built>(LotPackBuilder.Build(pack.Pack, new LevelIndex(0), Plans.Golden)).Level.Level), level.Text);
        }

        [Fact]
        public void A_count_of_zero_builds_nothing_and_exits_0()
        {
            CliResult result = CliProcess.Run("gen", "campaign-jam", "0");

            Assert.Equal(0, result.ExitCode);
            Assert.StartsWith("built 0/0, ", result.Output, StringComparison.Ordinal);
            Assert.Single(result.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries));
        }

        [Fact]
        public void A_pack_id_with_no_room_for_its_level_ids_exits_2()
        {
            // 60 characters: a valid pack id, but {packId}-{slot:0000} would have 65.
            string pack = new string('a', 60);

            CliResult result = CliProcess.Run("gen", pack, "1");

            Assert.Equal((2, "the pack id is too long: level ids {packId}-{slot:0000} have at most 64 characters\n"), (result.ExitCode, result.Output));
        }

        [Fact]
        public void Bad_arguments_exit_2_with_the_usage()
        {
            CliResult badCount = CliProcess.Run("gen", "campaign-jam", "many");
            CliResult badPack = CliProcess.Run("gen", "Campaign Jam", "1");

            Assert.Equal((2, "usage: gen <packId> <count> [outDir] [--plan <plan.json>]\n"), (badCount.ExitCode, badCount.Output));
            Assert.Equal((2, "usage: gen <packId> <count> [outDir] [--plan <plan.json>]\n"), (badPack.ExitCode, badPack.Output));
        }
    }
}
