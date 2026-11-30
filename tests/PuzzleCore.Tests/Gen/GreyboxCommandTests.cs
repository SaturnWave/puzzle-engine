using System;
using System.Collections.Generic;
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
    /// into the output folder; exit code 1, with a line for each misfit, when the plan does not fit the build, and when the
    /// files cannot be written; exit code 2 for bad arguments and a plan that is no greybox plan.
    /// </summary>
    public sealed class GreyboxCommandTests : IDisposable
    {
        private const string RefuseAll = "\"gates\": {\"greedyAtMost\": 0, \"planner3AtLeast\": 1000}";

        private readonly string _folder = Path.Combine(Path.GetTempPath(), "puzzle-greybox-cli-" + Guid.NewGuid().ToString("N"));

        public GreyboxCommandTests()
        {
            Directory.CreateDirectory(_folder);
        }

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
            string output = Path.Combine(_folder, "out");

            CliResult result = CliProcess.Run("greybox", "greybox-cli", output, "--plan", PlanFile(FirstCoupleOnly()));
            string[] lines = result.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries);

            Assert.Equal(0, result.ExitCode);
            Assert.Equal(16, lines.Length);
            Assert.All(lines.Take(11), line => Assert.Matches("^ *[0-9]+  warm-up  [0-9]x[0-9]  ", line));
            Assert.Matches(new Regex("^forms greybox-cli-a and greybox-cli-b: 13 levels each, graded and written to " + Regex.Escape(output) + ", [0-9]+ ms$"), lines[15]);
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

            // The couple's lines say what the report says.
            string[] candidates = File.ReadAllText(Path.Combine(output, "greybox-cli.candidates.csv")).Split('\n', StringSplitOptions.RemoveEmptyEntries).Skip(1).ToArray();
            Assert.Equal(3, candidates.Length);
            for (int index = 0; index < 3; index++)
            {
                string[] fields = candidates[index].Split(',');
                Assert.Matches(
                    "^ *" + fields[1] + "  couple 0  .*  plain twin: greedyWon=" + fields[3] + " planner3Won=" + fields[4] + " \\(per mille\\)$",
                    lines[11 + index]);
            }

            string[] couple = File.ReadAllText(Path.Combine(output, "greybox-cli.couples.csv")).Split('\n', StringSplitOptions.RemoveEmptyEntries)[1].Split(',');
            Assert.Equal(
                string.Concat(
                    "couple 0: keeps slots ", couple[1], " and ", couple[2], " of 3; plain twins' Won per mille: Greedy ", couple[3], " and ",
                    couple[4], " (gap ", couple[5], "), Planner3 ", couple[6], " and ", couple[7], " (gap ", couple[8], ")"),
                lines[14]);
        }

        [Fact]
        public void Greybox_without_an_output_folder_says_it_wrote_nothing()
        {
            CliResult result = CliProcess.Run("greybox", "greybox-cli", "--plan", PlanFile(FirstCoupleOnly()));

            Assert.Equal(0, result.ExitCode);
            Assert.Matches("\nforms greybox-cli-a and greybox-cli-b: 13 levels each, not written \\(no output folder\\), [0-9]+ ms\n$", result.Output);
        }

        [Fact]
        public void A_warm_up_slot_left_out_and_a_couple_short_of_three_candidates_are_named_and_nothing_is_written()
        {
            // Gates that refuse any level Greedy ever wins or Planner3 ever loses leave out warm-up slot 10 and couple 0's
            // candidates. In the cut plan, couple 0's segment is the last line before the segments close, and slot 10's
            // (one slot) the line before it.
            string[] lines = FirstCoupleOnly().Split('\n');
            int couple = Array.LastIndexOf(lines, "  ]") - 1;
            int lastWarmUp = couple - 1;
            Assert.Contains("{\"slots\": 1, ", lines[lastWarmUp], StringComparison.Ordinal);
            lines[lastWarmUp] = Regex.Replace(lines[lastWarmUp], "\"gates\": \\{[^}]*\\}", RefuseAll);
            lines[couple] = Regex.Replace(lines[couple], "\"gates\": \\{[^}]*\\}", RefuseAll);
            string output = Path.Combine(_folder, "out");

            CliResult result = CliProcess.Run("greybox", "greybox-cli", output, "--plan", PlanFile(string.Join("\n", lines)));
            string[] printed = result.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries);

            Assert.Equal(1, result.ExitCode);
            Assert.Matches("^  10  warm-up  REJECTED  GatesRejected$", printed[10]);
            Assert.Equal("warm-up slot 10 left out: GatesRejected", printed[^2]);
            Assert.Matches("^couple 0 \\(slots 11-13\\): candidates built [0-2], a couple needs 3: give its segment more slots$", printed[^1]);
            Assert.False(Directory.Exists(output));
        }

        [Fact]
        public void Greybox_that_cannot_write_its_files_says_why_in_one_line()
        {
            // The output folder's path is a file's.
            string blocked = Path.Combine(_folder, "blocked");
            File.WriteAllText(blocked, "a file, not a folder");

            CliResult result = CliProcess.Run("greybox", "greybox-cli", blocked, "--plan", PlanFile(FirstCoupleOnly()));

            Assert.Equal(1, result.ExitCode);
            Assert.StartsWith("cannot write the forms to " + blocked + ": ", result.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries)[^1], StringComparison.Ordinal);
            Assert.DoesNotContain("   at ", result.Output, StringComparison.Ordinal);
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
        public void Greybox_refuses_a_bad_or_too_long_pack_id_and_an_empty_output_folder()
        {
            string plan = RepositoryLayout.FullPath(CommittedGreybox.PlanPath);

            CliResult bad = CliProcess.Run("greybox", "Bad", "--plan", plan);
            CliResult emptyFolder = CliProcess.Run("greybox", "greybox-cli", string.Empty, "--plan", plan);
            CliResult tooLong = CliProcess.Run("greybox", new string('g', 58), "--plan", plan);
            CliResult extra = CliProcess.Run("greybox", "greybox-cli", _folder, "more", "--plan", plan);

            Assert.Equal((2, "usage: greybox <packId> [outDir] [--plan <plan.json>]\n"), (bad.ExitCode, bad.Output));
            Assert.Equal((2, "usage: greybox <packId> [outDir] [--plan <plan.json>]\n"), (emptyFolder.ExitCode, emptyFolder.Output));
            Assert.Equal(
                (2, "the pack id is too long: the forms' level ids {packId}-a-{slot:0000} have at most 64 characters\n"),
                (tooLong.ExitCode, tooLong.Output));
            Assert.Equal(2, extra.ExitCode);
            Assert.StartsWith("usage:\n", extra.Output, StringComparison.Ordinal);
        }

        /// <summary>The plan's text in a file of the test's folder; its path.</summary>
        private string PlanFile(string text)
        {
            string path = Path.Combine(_folder, "plan-" + Guid.NewGuid().ToString("N") + ".json");
            File.WriteAllText(path, text);
            return path;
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

        private static string[] WithoutLastComma(IEnumerable<string> lines)
        {
            string[] kept = lines.ToArray();
            kept[^1] = kept[^1].TrimEnd(',');
            return kept;
        }
    }
}
