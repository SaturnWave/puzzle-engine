using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using PuzzleCore.Bot;
using PuzzleCore.Randomness;
using PuzzleCore.Records;
using PuzzleCore.Search;

namespace PuzzleCore.Gen
{
    /// <summary>The fixed names the bands' report writes. Never an enum's ToString or ordinal.</summary>
    public static class BandNames
    {
        public static string Of(BandLevels levels) => levels switch
        {
            BandLevels.Covered => "covered",
            BandLevels.Plain => "plain",
            BandLevels.CoveredMinusPlain => "covered_minus_plain",
            _ => throw new ArgumentOutOfRangeException(nameof(levels), levels, "Unknown band levels."),
        };

        public static string Of(GoodWhen goodWhen) => goodWhen switch
        {
            GoodWhen.AtLeast => "at_least",
            GoodWhen.AtMost => "at_most",
            GoodWhen.Above => "above",
            _ => throw new ArgumentOutOfRangeException(nameof(goodWhen), goodWhen, "Unknown good side."),
        };

        public static string Of(BandVerdict verdict) => verdict switch
        {
            BandVerdict.Met => "met",
            BandVerdict.NotMet => "not_met",
            BandVerdict.Unsettled => "unsettled",
            _ => throw new ArgumentOutOfRangeException(nameof(verdict), verdict, "Unknown verdict."),
        };

        public static string Of(CoupleBoard board) => board switch
        {
            CoupleBoard.First => "first",
            CoupleBoard.Second => "second",
            _ => throw new ArgumentOutOfRangeException(nameof(board), board, "Unknown couple board."),
        };
    }

    /// <summary>
    /// The bands' report (P13's rehearsal): the printed summary, {packId}.bands.csv with one row per figure and band check,
    /// and {packId}.bands-boards.csv with one row per board, kind and profile. Every number is an integer, written with
    /// invariant digits: a figure's per mille rounded down from its counts (a difference to the nearest, half away from
    /// zero), its standard error in tenths of a per mille, and its interval's ends rounded outwards, a share's within
    /// 0-1000 and a difference's within -1000-1000. Reports, not contracts; written with '\n' line ends.
    /// </summary>
    public static class GreyboxBandsReport
    {
        public const string FiguresHeader =
            "measure,profile,levels,slack,hits,whole,permille,se_tenths_permille,low_permille,high_permille,band,line_permille,good_when,verdict,beside_players";

        public const string BoardsHeader =
            "couple,board,slack,vehicles,bays,colours,latest_fail_permille,late_fail_possible,kind,level_id,profile,runs,won,fails,near_misses,"
            + "late_near_misses,deduction_fails,near_miss_permille,near_miss_low_permille,near_miss_high_permille";

        public static string FiguresFileName(PackId pack) => pack.Value + ".bands.csv";

        public static string BoardsFileName(PackId pack) => pack.Value + ".bands-boards.csv";

        public static string TextFileName(PackId pack) => pack.Value + ".bands.txt";

        /// <summary>The figure's per mille: from its counts, rounded down; a difference's to the nearest.</summary>
        public static int PerMilleOf(BandFigure figure) => figure.Counts.TryGet(out FigureCounts? counts)
            ? BandStatistics.PerMilleOf(counts.Hits, counts.Whole)
            : figure.Estimate.NearestPerMille;

        /// <summary>The interval's ends in per mille, rounded outwards: a share's within 0-1000, a difference's within -1000-1000.</summary>
        public static (int Low, int High) IntervalOf(BandFigure figure)
        {
            int floor = figure.Levels == BandLevels.CoveredMinusPlain ? -1000 : 0;
            return (figure.Estimate.LowPerMille(floor), figure.Estimate.HighPerMille(1000));
        }

        public static string FiguresCsv(GreyboxBotLines lines)
        {
            var csv = new StringBuilder();
            csv.Append(FiguresHeader).Append('\n');
            foreach (BandFigure figure in lines.Figures)
            {
                (int low, int high) = IntervalOf(figure);
                string[] start =
                {
                    figure.Measure,
                    BotNames.Of(figure.Profile),
                    BandNames.Of(figure.Levels),
                    figure.Slack.TryGet(out int slack) ? Number(slack) : string.Empty,
                    figure.Counts.TryGet(out FigureCounts? counts) ? Number(counts.Hits) : string.Empty,
                    counts is not null ? Number(counts.Whole) : string.Empty,
                    Number(PerMilleOf(figure)),
                    Number(figure.Estimate.StandardErrorTenths),
                    Number(low),
                    Number(high),
                };
                if (figure.Checks.IsEmpty)
                {
                    csv.Append(string.Join(",", start.Concat(new[] { string.Empty, string.Empty, string.Empty, string.Empty, string.Empty }))).Append('\n');
                    continue;
                }

                foreach (BandCheck check in figure.Checks)
                {
                    csv.Append(string.Join(",", start.Concat(new[]
                    {
                        check.Band, Number(check.Line.PerMille), BandNames.Of(check.Line.GoodWhen), BandNames.Of(check.Verdict), check.BesidePlayers ? "yes" : "no",
                    }))).Append('\n');
                }
            }

            return csv.ToString();
        }

        public static string BoardsCsv(GreyboxBotLines lines)
        {
            var csv = new StringBuilder();
            csv.Append(BoardsHeader).Append('\n');
            foreach (BandBoard board in lines.Boards)
            {
                foreach (BandLevels levels in new[] { BandLevels.Covered, BandLevels.Plain })
                {
                    SimReportLevel level = board.LevelOf(levels);
                    foreach (BotProfileId profile in GreyboxBandLines.Profiles)
                    {
                        SimTally tally = level.Profiles[profile];
                        Option<(int Low, int High)> wilson = BandStatistics.WilsonPerMille(tally.NearMisses, tally.Fails);
                        csv.Append(string.Join(",", new[]
                        {
                            Number(board.Couple),
                            BandNames.Of(board.Board),
                            Number(board.Facts.Slack),
                            Number(board.Facts.Vehicles),
                            Number(board.Facts.Bays),
                            Number(board.Facts.Colours),
                            board.Facts.LatestFailPerMille.TryGet(out int latest) ? Number(latest) : string.Empty,
                            board.Facts.LateFailPossible ? "yes" : "no",
                            ContractNames.Of(level.Kind),
                            level.Id.Value,
                            BotNames.Of(profile),
                            Number(tally.Runs),
                            Number(tally.Won),
                            Number(tally.Fails),
                            Number(tally.NearMisses),
                            Number(tally.LateNearMisses),
                            Number(tally.DeductionFails),
                            tally.Fails > 0 ? Number(BandStatistics.PerMilleOf(tally.NearMisses, tally.Fails)) : string.Empty,
                            wilson.TryGet(out (int Low, int High) bounds) ? Number(bounds.Low) : string.Empty,
                            wilson.HasValue ? Number(bounds.High) : string.Empty,
                        })).Append('\n');
                    }
                }
            }

            return csv.ToString();
        }

        /// <summary>The printed summary: what was counted, each figure with its interval and band checks, the near misses by tenth, and the timing log's fail records.</summary>
        public static string Text(GreyboxBotLines lines)
        {
            var text = new StringBuilder();
            int late = lines.Boards.Count(board => board.Facts.LateFailPossible);
            int lateSeen = lines.Boards.Count(board => board.Facts.LateFailPossible && LateFailSeen(board));
            text.Append("greybox bands, bot-side lines (P13 rehearsal, Q95): ").Append(lines.Pack.Value)
                .Append(", forms ").Append(string.Join(" and ", lines.FailRecords.Select(form => form.Form.Value))).Append('\n');
            text.Append("boards: ").Append(Number(lines.Boards.Count)).Append(" (").Append(Number(lines.Boards.Count / 2))
                .Append(" couples), each covered in one form and plain in the other; ").Append(Number(lines.RunsPerLevel))
                .Append(" runs a level and profile; 95% intervals, the estimate +- 1.96 standard errors\n");
            text.Append("late fails (cleared_permille 700 or more) possible by the count on ").Append(Number(late)).Append(" of ").Append(Number(lines.Boards.Count))
                .Append(" boards; some bot run failed that late on ").Append(Number(lateSeen)).Append(" of them\n");
            foreach (BandFigure figure in lines.Figures)
            {
                (int low, int high) = IntervalOf(figure);
                text.Append(figure.Measure).Append("  ").Append(BotNames.Of(figure.Profile)).Append("  ").Append(BandNames.Of(figure.Levels));
                if (figure.Slack.TryGet(out int slack))
                {
                    text.Append("  slack ").Append(Number(slack));
                }

                if (figure.Counts.TryGet(out FigureCounts? counts))
                {
                    text.Append("  ").Append(Number(counts.Hits)).Append('/').Append(Number(counts.Whole));
                }

                text.Append("  ").Append(Number(PerMilleOf(figure))).Append(" per mille, SE ").Append(Tenths(figure.Estimate.StandardErrorTenths))
                    .Append(", 95% ").Append(Number(low)).Append(" to ").Append(Number(high));
                foreach (BandCheck check in figure.Checks)
                {
                    text.Append("  [row ").Append(check.Band).Append(": ").Append(SideOf(check.Line.GoodWhen))
                        .Append(Number(check.Line.PerMille)).Append(" is good: ").Append(BandNames.Of(check.Verdict))
                        .Append(check.BesidePlayers ? ", beside the players' line" : string.Empty).Append(']');
                }

                text.Append('\n');
            }

            foreach (TenthCounts tenths in lines.Tenths)
            {
                text.Append("by tenth of cleared_permille, ").Append(BotNames.Of(tenths.Profile)).Append(' ').Append(BandNames.Of(tenths.Levels))
                    .Append(", near misses of fails:");
                for (int tenth = 0; tenth < SimTally.Tenths; tenth++)
                {
                    text.Append(' ').Append(Number(tenth)).Append('=').Append(Number(tenths.NearMisses[tenth])).Append('/').Append(Number(tenths.Fails[tenth]));
                }

                text.Append('\n');
            }

            foreach (FailRecordLevels form in lines.FailRecords)
            {
                text.Append("timing log: Planner3 failed at least once on ").Append(Number(form.Levels)).Append(" of the ").Append(Number(form.Of))
                    .Append(" levels of ").Append(form.Form.Value).Append(" (sim writes each one's first failed run as a record)\n");
            }

            return text.ToString();
        }

        /// <summary>Whether some run of a shown profile failed at cleared_permille 700 or more on either of the board's levels.</summary>
        private static bool LateFailSeen(BandBoard board) =>
            new[] { board.Covered, board.Plain }.Any(level => GreyboxBandLines.Profiles.Any(profile => level.Profiles[profile].LateFails > 0));

        /// <summary>The good side's words before the line, in the printed report.</summary>
        private static string SideOf(GoodWhen goodWhen) => goodWhen switch
        {
            GoodWhen.AtLeast => "at least ",
            GoodWhen.AtMost => "at most ",
            GoodWhen.Above => "more than ",
            _ => throw new ArgumentOutOfRangeException(nameof(goodWhen), goodWhen, "Unknown good side."),
        };

        private static string Tenths(int tenths) =>
            string.Concat(Number(tenths / 10), ".", Number(tenths % 10));

        private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

        private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);
    }
}
