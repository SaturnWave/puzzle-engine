using System;
using System.Linq;
using PuzzleCore.Bot;
using PuzzleCore.Gen;
using PuzzleCore.Play;
using PuzzleCore.Tests.Support;
using Xunit;

namespace PuzzleCore.Tests.Gen
{
    /// <summary>
    /// sim's two reports read back (P13's band rehearsal): every count sim's runs hold comes back, and a report sim did not
    /// write is refused with its file and line named.
    /// </summary>
    public sealed class SimReportReaderTests
    {
        private static SimPack Sim => CutGreybox.Sim(GreyboxForm.A);

        [Fact]
        public void Reading_sims_reports_back_gives_every_count_its_runs_hold()
        {
            SimReport report = Read(LotSimCsv.Write(Sim), LotSimCsv.WriteFails(Sim));
            SimSlot.Simulated[] levels = Sim.Simulated.ToArray();

            Assert.Equal(levels.Select(level => level.Id), report.Levels.Select(level => level.Id));
            Assert.Equal(levels.Select(level => level.Slot), report.Levels.Select(level => level.Slot));
            for (int index = 0; index < levels.Length; index++)
            {
                foreach (SimProfileRuns runs in levels[index].Profiles)
                {
                    SimTally tally = report.Levels[index].Profiles[runs.Profile.Id];
                    SimRun[] failed = runs.Runs.Where(run => run.Failed).ToArray();
                    Assert.Equal(runs.Runs.Count, tally.Runs);
                    Assert.Equal(runs.Count(BotEndReason.Won), tally.Won);
                    Assert.Equal(failed.Length, tally.Fails);
                    Assert.Equal(runs.NearMisses, tally.NearMisses);
                    Assert.Equal(runs.LateFails, Enumerable.Range(7, 3).Sum(tenth => tally.FailsByTenth[tenth]));
                    Assert.Equal(Enumerable.Range(0, 10).Select(tenth => failed.Count(run => run.Cleared.Value / 100 == tenth)), tally.FailsByTenth);
                    Assert.Equal(Enumerable.Range(0, 10).Select(tenth => failed.Count(run => run.IsNearMiss && run.Cleared.Value / 100 == tenth)), tally.NearMissesByTenth);
                    Assert.Equal(failed.Count(run => run.IsNearMiss && run.IsLateFail), tally.LateNearMisses);
                    Assert.Equal(failed.Count(run => run.Cause.TryGet(out FailCause? cause) && cause is FailCause.Deduction), tally.DeductionFails);
                    Assert.Equal(failed.Count(run => run.Cause.TryGet(out FailCause? cause) && cause is FailCause.Capacity), tally.CapacityFails);
                    Assert.Equal(failed.Count(run => run.Cause.TryGet(out FailCause? cause) && cause is FailCause.Unknown), tally.UnknownCauseFails);
                    Assert.Equal(failed.Count(run => !run.Cause.HasValue), tally.FailsWithoutCause);
                }
            }

            // Planner3's causes were worked out, so every Planner3 fail has one.
            Assert.All(report.Levels, level => Assert.Equal(0, level.Profiles[BotProfileId.Planner3].FailsWithoutCause));
            Assert.Contains(report.Levels, level => level.Profiles[BotProfileId.Planner3].CapacityFails > 0);
        }

        [Fact]
        public void A_report_that_does_not_end_its_last_line_or_has_another_header_is_refused()
        {
            string sim = LotSimCsv.Write(Sim);
            string fails = LotSimCsv.WriteFails(Sim);

            Assert.Equal("sim.csv: the report does not end its last line with a line end, as sim writes it", Problem(sim.TrimEnd('\n'), fails));
            Assert.Equal("sim-fails.csv: the report does not end its last line with a line end, as sim writes it", Problem(sim, string.Empty));
            Assert.Equal("sim.csv: line 1 is not sim's header", Problem(sim.Replace("level_id,slot", "level,slot", StringComparison.Ordinal), fails));
            Assert.Equal("sim-fails.csv: line 1 is not sim's fails header", Problem(sim, fails.Replace("cleared_tenth", "tenth", StringComparison.Ordinal)));
        }

        [Fact]
        public void A_row_with_other_fields_names_or_numbers_is_refused_at_its_line()
        {
            string fails = LotSimCsv.WriteFails(Sim);

            string sim = LotSimCsv.Write(Sim);

            // Line 2 is the first level's Greedy Won row, line 3 its Greedy NoLegalMove row (a fail reason).
            Assert.StartsWith("sim.csv: line 2 has 16 fields, not 17", Problem(WithLine(sim, 1, line => line[..line.LastIndexOf(',')]), fails), StringComparison.Ordinal);
            Assert.StartsWith("sim.csv: line 2 does not name a profile", Problem(WithLine(sim, 1, line => ReplaceField(line, 4, "Lazy")), fails), StringComparison.Ordinal);
            Assert.StartsWith("sim.csv: line 2 does not name a profile", Problem(WithLine(sim, 1, line => ReplaceField(line, 6, "0" + line.Split(',')[6])), fails), StringComparison.Ordinal);
            Assert.StartsWith("sim.csv: line 2 does not start with a level id", Problem(WithLine(sim, 1, line => ReplaceField(line, 2, "Easy")), fails), StringComparison.Ordinal);
            Assert.StartsWith("sim.csv: line 2 has an unknown rung D9", Problem(WithLine(sim, 1, line => ReplaceField(line, 3, "D9")), fails), StringComparison.Ordinal);
            Assert.StartsWith("sim.csv: line 2 has a near-miss count on a reason that is no fail", Problem(WithLine(sim, 1, line => ReplaceField(line, 7, "0")), fails), StringComparison.Ordinal);
            Assert.StartsWith("sim.csv: line 3 has no near-miss count on a fail reason", Problem(WithLine(sim, 2, line => ReplaceField(line, 7, string.Empty)), fails), StringComparison.Ordinal);
            Assert.StartsWith("sim.csv: line 3 gives level greybox-cli-a-0000 another slot, kind or rung", Problem(WithLine(sim, 2, line => ReplaceField(line, 1, "5")), fails), StringComparison.Ordinal);
        }

        [Fact]
        public void A_level_must_list_every_profile_and_end_reason_in_order_before_the_next_starts()
        {
            string[] lines = LotSimCsv.Write(Sim).Split('\n');
            string fails = LotSimCsv.WriteFails(Sim);
            // Each level has 20 rows, four profiles of five end reasons: lines 2-21 are the first level's.
            string swapped = string.Join("\n", lines.Take(1).Append(lines[2]).Append(lines[1]).Concat(lines.Skip(3)));
            string cut = string.Join("\n", lines.Take(20).Concat(lines.Skip(21)));
            string lastCut = string.Join("\n", lines.Take(lines.Length - 2).Append(string.Empty));

            Assert.StartsWith("sim.csv: line 2 is not the next profile and end reason of level greybox-cli-a-0000", Problem(swapped, fails), StringComparison.Ordinal);
            Assert.StartsWith("sim.csv: line 21 starts level greybox-cli-a-0001 before greybox-cli-a-0000 lists every profile", Problem(cut, fails), StringComparison.Ordinal);
            Assert.Equal("sim.csv: level greybox-cli-a-0012 does not list every profile and end reason", Problem(lastCut, fails));
        }

        [Fact]
        public void The_fails_report_must_count_exactly_the_fails_and_near_misses_of_sims_report()
        {
            string sim = LotSimCsv.Write(Sim);
            string fails = LotSimCsv.WriteFails(Sim);
            string[] lines = fails.Split('\n');

            Assert.StartsWith("sim-fails.csv: level greybox-cli-a-", Problem(sim, string.Join("\n", lines.Take(1).Concat(lines.Skip(2)))), StringComparison.Ordinal);
            Assert.EndsWith("the fails report does not count the fails and near misses of sim's report", Problem(sim, string.Join("\n", lines.Take(1).Concat(lines.Skip(2)))), StringComparison.Ordinal);
            Assert.StartsWith("sim-fails.csv: line 2 names a level and slot", Problem(sim, WithLine(fails, 1, line => line.Replace("greybox-cli-a-", "greybox-cli-b-", StringComparison.Ordinal))), StringComparison.Ordinal);
            Assert.StartsWith("sim-fails.csv: line 2 does not hold", Problem(sim, WithLine(fails, 1, line => ReplaceField(line, 4, "10"))), StringComparison.Ordinal);
            Assert.StartsWith("sim-fails.csv: line 2 does not hold", Problem(sim, WithLine(fails, 1, line => ReplaceField(line, 7, "0"))), StringComparison.Ordinal);
            Assert.StartsWith("sim-fails.csv: line 2 does not hold", Problem(sim, WithLine(fails, 1, line => ReplaceField(line, 3, "Maybe"))), StringComparison.Ordinal);
        }

        [Fact]
        public void A_losing_move_back_must_fit_its_fail_cause()
        {
            string sim = LotSimCsv.Write(Sim);
            string[] lines = LotSimCsv.WriteFails(Sim).Split('\n');
            int planner3 = Array.FindIndex(lines, line => line.Split(',') is { Length: 8 } fields && fields[5] == "Capacity");
            int greedy = Array.FindIndex(lines, line => line.Split(',') is { Length: 8 } fields && fields[2] == "Greedy");

            Assert.StartsWith("sim-fails.csv: line " + (planner3 + 1).ToString(System.Globalization.CultureInfo.InvariantCulture) + " has a losing_move_back that does not fit its cause",
                Problem(sim, WithLine(string.Join("\n", lines), planner3, line => ReplaceField(line, 6, string.Empty))), StringComparison.Ordinal);
            Assert.StartsWith("sim-fails.csv: line " + (greedy + 1).ToString(System.Globalization.CultureInfo.InvariantCulture) + " has a losing_move_back that does not fit its cause",
                Problem(sim, WithLine(string.Join("\n", lines), greedy, line => ReplaceField(line, 6, "1"))), StringComparison.Ordinal);
        }

        private static SimReport Read(string sim, string fails) =>
            SimReportReader.Read(sim, fails, "sim.csv", "sim-fails.csv") is SimReportResult.Read read
                ? read.Report
                : throw new InvalidOperationException("sim's own reports do not read back.");

        private static string Problem(string sim, string fails) =>
            Assert.IsType<SimReportResult.Invalid>(SimReportReader.Read(sim, fails, "sim.csv", "sim-fails.csv")).Problem;

        /// <summary>The text with its line at the index (from 0, the header) changed.</summary>
        private static string WithLine(string text, int index, Func<string, string> change)
        {
            string[] lines = text.Split('\n');
            lines[index] = change(lines[index]);
            return string.Join("\n", lines);
        }

        private static string ReplaceField(string line, int field, string value)
        {
            string[] fields = line.Split(',');
            fields[field] = value;
            return string.Join(",", fields);
        }
    }
}
