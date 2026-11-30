using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using PuzzleCore.Packs;
using PuzzleCore.Tests.Support;
using Xunit;

namespace PuzzleCore.Tests.Gen
{
    /// <summary>
    /// The greybox command as a user runs it (P12 item 2): a line per slot and per couple, both forms and the report written
    /// into the output folder; exit code 1 and a line for each couple short of two candidates; exit code 2 for bad arguments
    /// and a plan that is no greybox plan.
    /// </summary>
    public sealed class GreyboxCommandTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "puzzle-greybox-cli-" + Guid.NewGuid().ToString("N"));

        public void Dispose()
        {
            if (Directory.Exists(_folder))
            {
                Directory.Delete(_folder, recursive: true);
            }
        }

        [Fact]
        public void Greybox_with_an_output_folder_writes_both_forms_and_the_report()
        {
            Directory.CreateDirectory(_folder);
            string plan = Path.Combine(_folder, "first-couple.plan.json");
            File.WriteAllText(plan, FirstCoupleOnly());
            string output = Path.Combine(_folder, "out");

            CliResult result = CliProcess.Run("greybox", "greybox-cli", output, "--plan", plan);
            string[] lines = result.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries);

            Assert.Equal(0, result.ExitCode);
            Assert.Equal(16, lines.Length);
            Assert.All(lines.Take(11), line => Assert.Contains("  warm-up  ", line, StringComparison.Ordinal));
            Assert.All(lines.Skip(11).Take(3), line => Assert.Contains("  couple 0  ", line, StringComparison.Ordinal));
            Assert.StartsWith("couple 0: keeps slots ", lines[14], StringComparison.Ordinal);
            Assert.StartsWith("forms greybox-cli-a and greybox-cli-b: 13 levels each, ", lines[15], StringComparison.Ordinal);
            Assert.Equal(
                new[]
                {
                    "greybox-cli-a.build.csv", "greybox-cli-a.grades.csv", "greybox-cli-a.pack.json", "greybox-cli-a.presentation.json",
                    "greybox-cli-b.build.csv", "greybox-cli-b.grades.csv", "greybox-cli-b.pack.json", "greybox-cli-b.presentation.json",
                    "greybox-cli.candidates.csv", "greybox-cli.couples.csv",
                },
                Directory.GetFiles(output).Select(Path.GetFileName).Where(name => !name!.EndsWith(".pc-lot", StringComparison.Ordinal)).OrderBy(name => name, StringComparer.Ordinal));
            Assert.Equal(26, Directory.GetFiles(output, "*.pc-lot").Length);
            PackFile formA = Assert.IsType<PackReadResult.Read>(PackJson.Read(File.ReadAllText(Path.Combine(output, "greybox-cli-a.pack.json")))).File;
            Assert.Equal(13, formA.Levels.Count);
        }

        [Fact]
        public void A_couple_short_of_two_candidates_is_named_and_the_build_writes_nothing()
        {
            // Gates that refuse any level Greedy ever wins or Planner3 ever loses leave couple 0 short.
            Directory.CreateDirectory(_folder);
            string plan = Path.Combine(_folder, "refused-couple.plan.json");
            string[] lines = FirstCoupleOnly().Split('\n');
            int couple = Array.FindLastIndex(lines, line => line.Contains("\"covers\":", StringComparison.Ordinal));
            lines[couple] = Regex.Replace(lines[couple], "\"gates\": \\{[^}]*\\}", "\"gates\": {\"greedyAtMost\": 0, \"planner3AtLeast\": 1000}");
            File.WriteAllText(plan, string.Join("\n", lines));
            string output = Path.Combine(_folder, "out");

            CliResult result = CliProcess.Run("greybox", "greybox-cli", output, "--plan", plan);
            string[] printed = result.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries);

            Assert.Equal(1, result.ExitCode);
            Assert.Matches("^couple 0 \\(slots 11-13\\): candidates built [01], a couple needs 2: give its segment more slots$", printed[^1]);
            Assert.False(Directory.Exists(output));
        }

        [Fact]
        public void Greybox_refuses_a_plan_that_is_no_greybox_plan()
        {
            // Without --plan the CLI builds from the golden plan, which runs on without end.
            CliResult golden = CliProcess.Run("greybox", "greybox-cli");

            Assert.Equal(2, golden.ExitCode);
            Assert.Equal("the plan is no greybox plan: Endless in segment 6\n", golden.Output);
        }

        [Fact]
        public void Greybox_refuses_a_bad_or_too_long_pack_id()
        {
            string plan = RepositoryLayout.FullPath(CommittedGreybox.PlanPath);

            CliResult bad = CliProcess.Run("greybox", "Bad", "--plan", plan);
            CliResult tooLong = CliProcess.Run("greybox", new string('g', 58), "--plan", plan);
            CliResult extra = CliProcess.Run("greybox", "greybox-cli", _folder, "more", "--plan", plan);

            Assert.Equal((2, "usage: greybox <packId> [outDir] [--plan <plan.json>]\n"), (bad.ExitCode, bad.Output));
            Assert.Equal(
                (2, "the pack id is too long: the forms' level ids {packId}-a-{slot:0000} have at most 64 characters\n"),
                (tooLong.ExitCode, tooLong.Output));
            Assert.Equal(2, extra.ExitCode);
            Assert.StartsWith("usage:\n", extra.Output, StringComparison.Ordinal);
        }

        /// <summary>
        /// The committed greybox plan cut after its first couple, a plan the CLI builds in seconds: the warm-up's segments and
        /// couple 0's, and the boards they use (the plan reader refuses a board no segment uses). The file has one board and
        /// one segment per line.
        /// </summary>
        private static string FirstCoupleOnly()
        {
            string[] lines = CommittedGreybox.Text("greybox-jam.plan.json").Split('\n');
            int boards = Array.IndexOf(lines, "  \"boards\": [");
            int boardsEnd = Array.IndexOf(lines, "  ],", boards);
            int segments = Array.IndexOf(lines, "  \"segments\": [");
            int kept = CommittedGreybox.Plan.Content.Segments.Count - CommittedGreybox.Plan.Couples.Count + 1;
            string[] keptSegments = WithoutLastComma(lines.Skip(segments + 1).Take(kept));
            string[] keptBoards = WithoutLastComma(lines.Skip(boards + 1).Take(boardsEnd - boards - 1)
                .Where(board => keptSegments.Any(segment => segment.Contains("\"board\": \"" + NameOf(board) + "\"", StringComparison.Ordinal))));
            return string.Join("\n", lines.Take(boards + 1)
                .Concat(keptBoards)
                .Concat(lines.Skip(boardsEnd).Take(segments - boardsEnd + 1))
                .Concat(keptSegments)
                .Append("  ]")
                .Append("}")
                .Append(string.Empty));
        }

        /// <summary>A board line's name: {"name": "seven-normal", ...}.</summary>
        private static string NameOf(string boardLine)
        {
            const string Start = "{\"name\": \"";
            int start = boardLine.IndexOf(Start, StringComparison.Ordinal) + Start.Length;
            return boardLine.Substring(start, boardLine.IndexOf('"', start) - start);
        }

        private static string[] WithoutLastComma(System.Collections.Generic.IEnumerable<string> lines)
        {
            string[] kept = lines.ToArray();
            kept[^1] = kept[^1].TrimEnd(',');
            return kept;
        }
    }
}
