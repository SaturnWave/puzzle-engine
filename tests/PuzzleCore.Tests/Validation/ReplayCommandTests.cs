using System;
using System.IO;
using System.Text;
using PuzzleCore.Tests.Support;
using Xunit;
using static PuzzleCore.Tests.Validation.ValidationRecords;

namespace PuzzleCore.Tests.Validation
{
    /// <summary>The replay command reads and refuses records as the validator does (P6).</summary>
    public sealed class ReplayCommandTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "puzzle-replay-cli-" + Guid.NewGuid().ToString("N"));

        public ReplayCommandTests() => Directory.CreateDirectory(_folder);

        public void Dispose() => Directory.Delete(_folder, recursive: true);

        [Fact]
        public void The_golden_win_replays_against_its_level()
        {
            CliResult result = Replay(GoldenPath("six-by-six-win.pc-record.json"));

            Assert.Equal(0, result.ExitCode);
            Assert.StartsWith("Valid {", result.Output, StringComparison.Ordinal);
        }

        [Fact]
        public void Another_rules_version_is_unsupported()
        {
            string record = Saved(Golden("six-by-six-win.pc-record.json").Replace("\"rulesVersion\": 1,", "\"rulesVersion\": 2,", StringComparison.Ordinal), new UTF8Encoding(false));

            CliResult result = Replay(record);

            Assert.Equal((1, "UnsupportedVersion\n"), (result.ExitCode, result.Output));
        }

        [Fact]
        public void A_byte_order_mark_is_part_of_the_record()
        {
            string record = Saved(Golden("six-by-six-win.pc-record.json"), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

            CliResult result = Replay(record);

            Assert.Equal((2, "$: not valid JSON\n"), (result.ExitCode, result.Output));
        }

        private static CliResult Replay(string recordPath) => CliProcess.Run("replay", GoldenPath("six-by-six.pc-lot"), recordPath);

        private string Saved(string text, Encoding encoding)
        {
            string path = Path.Combine(_folder, Guid.NewGuid().ToString("N") + ".pc-record.json");
            File.WriteAllText(path, text, encoding);
            return path;
        }
    }
}
