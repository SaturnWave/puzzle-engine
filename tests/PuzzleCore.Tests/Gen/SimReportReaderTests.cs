using System;
using System.Globalization;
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
            Assert.StartsWith("sim.csv: line 2 has a near-miss count on a reason that is no fail", Problem(WithLine(sim, 1, line => ReplaceField(line, 11, "5")), fails), StringComparison.Ordinal);
            Assert.StartsWith("sim.csv: line 2 does not count its runs with a mistake within its runs", Problem(WithLine(sim, 1, line => ReplaceField(line, 13, "999")), fails), StringComparison.Ordinal);
            Assert.StartsWith("sim.csv: line 2 does not count its runs with a mistake within its runs", Problem(WithLine(sim, 1, line => ReplaceField(line, 14, "-1")), fails), StringComparison.Ordinal);
            Assert.StartsWith("sim.csv: line 2 has guesses that are neither both counted nor both empty", Problem(WithLine(sim, 1, line => ReplaceField(ReplaceField(line, 15, "1"), 16, string.Empty)), fails), StringComparison.Ordinal);

            // Line 3, the first level's Greedy NoLegalMove row: no run ended so, so its near-miss counts are 0 and its per mille empty.
            Assert.StartsWith("sim.csv: line 3 has near-miss counts that do not add up to its runs", Problem(WithLine(sim, 2, line => ReplaceField(line, 8, "1")), fails), StringComparison.Ordinal);
            Assert.StartsWith("sim.csv: line 3 has a near-miss per mille that is not its counts'", Problem(WithLine(sim, 2, line => ReplaceField(line, 11, "0")), fails), StringComparison.Ordinal);
            Assert.StartsWith("sim.csv: line 3 counts more last-move mistakes with a Yes than near misses of Yes", Problem(WithLine(sim, 2, line => ReplaceField(line, 12, "1")), fails), StringComparison.Ordinal);

            // A SlotsFull row with runs: its per mille must be its Yes count's.
            int slotsFull = Array.FindIndex(sim.Split('\n'), line => line.Split(',') is { Length: 17 } fields && fields[5] == "SlotsFull" && fields[6] != "0");
            string perMille = sim.Split('\n')[slotsFull].Split(',')[11];
            string other = perMille == "1000" ? "999" : (int.Parse(perMille, System.Globalization.CultureInfo.InvariantCulture) + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
            Assert.StartsWith(
                "sim.csv: line " + (slotsFull + 1).ToString(System.Globalization.CultureInfo.InvariantCulture) + " has a near-miss per mille that is not its counts'",
                Problem(WithLine(sim, slotsFull, line => ReplaceField(line, 11, other)), fails),
                StringComparison.Ordinal);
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
        public void A_fail_row_counts_its_near_misses_exactly_and_only_wins_and_full_bays_count_runs()
        {
            string sim = LotSimCsv.Write(Sim);
            string fails = LotSimCsv.WriteFails(Sim);
            int slotsFull = RowWhere(sim, fields => fields[5] == "SlotsFull" && fields[6] != "0");
            int withNo = RowWhere(sim, fields => fields[5] == "SlotsFull" && fields[8] != "0");
            string noLess = WithLine(sim, withNo, line => ReplaceField(line, 8, (int.Parse(line.Split(',')[8], CultureInfo.InvariantCulture) - 1).ToString(CultureInfo.InvariantCulture)));

            // A SlotsFull row's four near-miss counts emptied to 0 fall short of its runs.
            Assert.StartsWith(
                "sim.csv: line " + Line(slotsFull) + " has near-miss counts that do not add up to its runs",
                Problem(WithLine(sim, slotsFull, line => ReplaceField(ReplaceField(ReplaceField(ReplaceField(line, 7, "0"), 8, "0"), 9, "0"), 10, "0")), fails),
                StringComparison.Ordinal);
            Assert.StartsWith("sim.csv: line " + Line(withNo) + " counts Unknown near misses, on which sim stops", Problem(WithLine(noLess, withNo, line => ReplaceField(line, 10, "1")), fails), StringComparison.Ordinal);

            // Lines 3 and 5 are the first level's Greedy NoLegalMove and Cycle rows.
            Assert.StartsWith("sim.csv: line 3 counts runs that ended NoLegalMove, which a Covered Lot run never does", Problem(WithLine(sim, 2, line => ReplaceField(line, 6, "1")), fails), StringComparison.Ordinal);
            Assert.StartsWith("sim.csv: line 5 counts runs that ended Cycle, which a Covered Lot run never does", Problem(WithLine(sim, 4, line => ReplaceField(line, 6, "1")), fails), StringComparison.Ordinal);
        }

        [Fact]
        public void A_profile_whose_runs_add_past_an_int_and_a_level_that_comes_back_are_refused()
        {
            string sim = LotSimCsv.Write(Sim);
            string fails = LotSimCsv.WriteFails(Sim);

            // The first level's Greedy Won and SlotsFull rows (lines 2 and 4) with two billion runs each, the fails all No.
            string huge = WithLine(
                WithLine(sim, 1, line => ReplaceField(line, 6, "2000000000")),
                3,
                line => string.Join(",", line.Split(',').Take(6).Concat(new[] { "2000000000", "0", "2000000000", "0", "0", "0", "0", "0", "0" }).Concat(line.Split(',').Skip(15))));
            Assert.StartsWith("sim.csv: line 4 gives Greedy more runs on level greybox-cli-a-0000 than a report can count", Problem(huge, fails), StringComparison.Ordinal);

            // The first level's first row again, right after the second level's first row (line 22).
            string[] lines = sim.Split('\n');
            string back = string.Join("\n", lines.Take(22).Append(lines[1]).Concat(lines.Skip(22)));
            Assert.StartsWith("sim.csv: line 23 comes back to level greybox-cli-a-0000 after another level", Problem(back, fails), StringComparison.Ordinal);
        }

        [Fact]
        public void The_fails_report_gives_causes_only_where_sim_works_them_out_repeats_no_line_and_names_each_levels_slot()
        {
            string sim = LotSimCsv.Write(Sim);
            string fails = LotSimCsv.WriteFails(Sim);
            int greedy = RowWhere(fails, fields => fields[2] == "Greedy");
            int yes = RowWhere(fails, fields => fields[3] == "Yes");
            string[] lines = fails.Split('\n');

            Assert.StartsWith(
                "sim-fails.csv: line " + Line(greedy) + " gives a fail cause for Greedy, whose causes sim never works out",
                Problem(sim, WithLine(fails, greedy, line => ReplaceField(ReplaceField(line, 5, "Capacity"), 6, "1"))),
                StringComparison.Ordinal);
            Assert.StartsWith("sim-fails.csv: line 3 repeats the fails of an earlier line", Problem(sim, string.Join("\n", lines.Take(2).Append(lines[1]).Concat(lines.Skip(2)))), StringComparison.Ordinal);
            Assert.StartsWith("sim-fails.csv: line 2 names a level and slot that sim's report does not list", Problem(sim, WithLine(fails, 1, line => ReplaceField(line, 1, "99"))), StringComparison.Ordinal);

            // A near miss of Yes turned into another kind: the fails still add up, the near misses no longer do.
            Assert.EndsWith(
                "the fails report does not count the fails and near misses of sim's report",
                Problem(sim, WithLine(fails, yes, line => ReplaceField(line, 3, "SpareUnavailable"))),
                StringComparison.Ordinal);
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
            SimReportReader.Read(new SimCsvText("sim.csv", sim), new SimFailsCsvText("sim-fails.csv", fails)) is SimReportResult.Read read
                ? read.Report
                : throw new InvalidOperationException("sim's own reports do not read back.");

        private static string Problem(string sim, string fails) =>
            Assert.IsType<SimReportResult.Invalid>(SimReportReader.Read(new SimCsvText("sim.csv", sim), new SimFailsCsvText("sim-fails.csv", fails))).Problem;

        /// <summary>The index (from 0, the header) of the first row whose fields satisfy the condition.</summary>
        private static int RowWhere(string text, Func<string[], bool> condition) =>
            Array.FindIndex(text.Split('\n'), line => line.Length > 0 && condition(line.Split(',')));

        private static string Line(int index) => (index + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);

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
