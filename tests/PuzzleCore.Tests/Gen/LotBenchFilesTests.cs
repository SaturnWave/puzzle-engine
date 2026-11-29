using System;
using System.IO;
using System.Linq;
using System.Text;
using PuzzleCore.Bot;
using PuzzleCore.Gen;
using PuzzleCore.Jam;
using PuzzleCore.Play;
using PuzzleCore.Records;
using PuzzleCore.Rules;
using Xunit;

namespace PuzzleCore.Tests.Gen
{
    /// <summary>
    /// The bench's files (P9): one row per sample, and every fail position as a record that replays to its fail on the level
    /// text written beside it, so the greybox's timing log can replay the fail screens on the reference phone (P13).
    /// </summary>
    public sealed class LotBenchFilesTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "puzzle-bench-files-" + Guid.NewGuid().ToString("N"));

        public void Dispose()
        {
            if (Directory.Exists(_folder))
            {
                Directory.Delete(_folder, recursive: true);
            }
        }

        [Fact]
        public void The_samples_file_has_its_header_and_one_row_per_sample_in_order()
        {
            BenchBuild build = LotBench.Build(3);
            ReadOnlyArray<BenchSample> samples = LotBench.PeakParSamples(build.Levels);

            string[] rows = LotBenchFiles.Csv(samples).Split('\n');

            Assert.Equal(LotBenchFiles.SamplesHeader, rows[0]);
            Assert.Equal(string.Empty, rows[^1]);
            Assert.Equal(samples.Count + 2, rows.Length);
            BenchSample first = samples[0];
            Assert.Equal(
                string.Join(",", first.Level.Value, "peakPar", "Found", "0", Number(first.Nodes.Value), Number(first.LargestSolve.Value), Number(first.Solves), string.Empty, string.Empty, string.Empty),
                rows[1]);
        }

        [Fact]
        public void Every_answer_has_its_fixed_name_in_the_samples_file()
        {
            Assert.Equal(
                new[]
                {
                    "Found", "Unsolvable", "BudgetExceeded", "Graded", "NeedsGuess", "Unique", "Multiple", "Contradiction", "Yes", "No",
                    "SpareUnavailable", "Unknown", "Winnable", "NotWinnable", "Capacity", "Deduction",
                },
                Enum.GetValues<BenchAnswer>().Select(LotBenchFiles.NameOf));
        }

        [Fact]
        public void Every_fail_position_is_written_as_a_record_that_replays_to_its_fail()
        {
            // The first level keeps one fail position and the others all of theirs, so a level with one fail is written too.
            BenchBuild build = LotBench.Build(3);
            ReadOnlyArray<BenchFail> all = LotBench.FailsOf(build.Levels);
            ReadOnlyArray<BenchFail> fails = ReadOnlyArray.CopyOf(all.Where((fail, index) => index == 0 || fail.Level.Id != all[0].Level.Id));
            ReadOnlyArray<BenchSample> samples = LotBench.NearMissSamples(fails);

            LotBenchFiles.Write(samples, fails, _folder);

            Assert.True(fails.Select(fail => fail.Level.Id).Distinct().Count() >= 2, "The fail positions come from fewer than two levels.");

            Assert.Equal(LotBenchFiles.Csv(samples), File.ReadAllText(Path.Combine(_folder, LotBenchFiles.SamplesFileName), Encoding.UTF8));
            string[] rows = LotBenchFiles.Csv(samples).Split('\n');
            Assert.EndsWith("," + BotNames.Of(fails[0].Profile.Id) + "," + Number(fails[0].Run) + "," + LotBenchFiles.RecordFileName(fails[0]), rows[1], StringComparison.Ordinal);
            Assert.All(rows.Skip(1).Where(row => row.Length > 0), row => Assert.True(File.Exists(Path.Combine(_folder, row.Split(',')[^1])), "No record file for: " + row));
            Assert.Equal(fails.Count, Directory.GetFiles(_folder, "*.pc-record.json").Length);
            Assert.Equal(fails.Select(fail => fail.Level.Id).Distinct().Count(), Directory.GetFiles(_folder, "*.pc-lot").Length);
            foreach (BenchFail fail in fails)
            {
                var record = Assert.IsType<RecordReadResult<Exit>.Read>(
                    RecordJson.Read(File.ReadAllText(Path.Combine(_folder, LotBenchFiles.RecordFileName(fail))), ExitJson.Instance)).Record;
                var text = Assert.IsType<LotTextResult.Read>(LotText.Read(File.ReadAllText(Path.Combine(_folder, LotPackFiles.LevelFileName(fail.Level.Id)))));
                LotLevel level = Assert.IsType<LoadResult.Loaded>(LotLoader.Load(text.Definition)).Level;
                var rules = new JamRules(level);

                ReplayReport report = Replay.Run(rules, rules.Start, record.Mode, record.Actions);

                Assert.Equal((LotBenchPlan.Pack, fail.Level.Id), (record.Level.Pack, record.Level.Level));
                Assert.IsType<Outcome.Failed>(Assert.IsType<ReplayVerdict.Valid>(report.Verdict).Outcome);
                Assert.Equal(
                    fail.Level.Id.Value + "." + fail.Profile.Name.ToLowerInvariant() + "-" + fail.Run.ToString("000", System.Globalization.CultureInfo.InvariantCulture) + ".pc-record.json",
                    LotBenchFiles.RecordFileName(fail));
            }
        }

        private static string Number(int value) => value.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }
}
