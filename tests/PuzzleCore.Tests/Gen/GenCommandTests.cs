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
    /// <summary>The gen command as a user runs it: the pack and its reports written into the output folder (P7).</summary>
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
            Assert.Equal(LotText.Write(Assert.IsType<BuildResult.Built>(LotPackBuilder.Build(pack.Pack, new LevelIndex(0))).Level.Level), level.Text);
        }
    }
}
