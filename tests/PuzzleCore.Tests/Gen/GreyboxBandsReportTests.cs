using System;
using System.Linq;
using PuzzleCore.Bot;
using PuzzleCore.Gen;
using PuzzleCore.Randomness;
using PuzzleCore.Records;
using PuzzleCore.Search;
using Xunit;

namespace PuzzleCore.Tests.Gen
{
    /// <summary>
    /// The bands' report on hand-made figures (P13's rehearsal): a share's per mille comes from its counts, a difference's is
    /// rounded to the nearest and its interval may go below zero, and each row and printed line says the figure, its interval
    /// and its band checks with their sides in words.
    /// </summary>
    public sealed class GreyboxBandsReportTests
    {
        private static readonly BandFigure NearMiss = new(
            Measure: "near_miss_of_fails",
            Profile: BotProfileId.Planner3,
            Levels: BandLevels.Covered,
            Slack: Option.None<int>(),
            Counts: Option.Some(new FigureCounts(Hits: 2301, Whole: 2637)),
            Estimate: new BandEstimate(2301.0 / 2637, 0.0064),
            Checks: ReadOnlyArray.Of(new BandCheck("1", GreyboxBandLines.CoreWorksNearMiss, BandVerdict.Met, BesidePlayers: false)));

        private static readonly BandFigure Late = new(
            Measure: "late_of_near_misses",
            Profile: BotProfileId.Planner3,
            Levels: BandLevels.Covered,
            Slack: Option.None<int>(),
            Counts: Option.Some(new FigureCounts(Hits: 755, Whole: 2301)),
            Estimate: new BandEstimate(755.0 / 2301, 0.0101),
            Checks: ReadOnlyArray.Of(new BandCheck("2", GreyboxBandLines.LateNearMiss, BandVerdict.NotMet, BesidePlayers: true)));

        private static readonly BandFigure Difference = new(
            Measure: "retry_won",
            Profile: BotProfileId.Greedy,
            Levels: BandLevels.CoveredMinusPlain,
            Slack: Option.Some(2),
            Counts: Option.None<FigureCounts>(),
            Estimate: new BandEstimate(-0.0124, 0.01),
            Checks: ReadOnlyArray.Empty<BandCheck>());

        [Fact]
        public void A_shares_per_mille_comes_from_its_counts_and_a_differences_from_its_estimate_to_the_nearest()
        {
            Assert.Equal(872, GreyboxBandsReport.PerMilleOf(NearMiss));
            Assert.Equal(-12, GreyboxBandsReport.PerMilleOf(Difference));
        }

        [Fact]
        public void A_differences_interval_may_go_below_zero_and_a_shares_stops_at_zero()
        {
            BandFigure lowShare = NearMiss with { Estimate = new BandEstimate(0.01, 0.02) };

            Assert.Equal((-32, 8), GreyboxBandsReport.IntervalOf(Difference));
            Assert.Equal((860, 886), GreyboxBandsReport.IntervalOf(NearMiss));
            Assert.Equal((0, 50), GreyboxBandsReport.IntervalOf(lowShare));
        }

        [Fact]
        public void Each_figure_has_a_row_per_band_check_or_one_without_any()
        {
            string csv = GreyboxBandsReport.FiguresCsv(LinesOf(NearMiss, Late, Difference));

            Assert.Equal(
                GreyboxBandsReport.FiguresHeader + "\n"
                + "near_miss_of_fails,Planner3,covered,,2301,2637,872,64,860,886,1,500,at_least,met,no\n"
                + "late_of_near_misses,Planner3,covered,,755,2301,328,101,308,348,2,500,above,not_met,yes\n"
                + "retry_won,Greedy,covered_minus_plain,2,,,-12,100,-32,8,,,,,\n",
                csv);
        }

        [Fact]
        public void Each_printed_line_says_the_figure_its_interval_and_its_checks_in_words()
        {
            string[] lines = GreyboxBandsReport.Text(LinesOf(NearMiss, Late, Difference)).Split('\n');

            Assert.Contains("near_miss_of_fails  Planner3  covered  2301/2637  872 per mille, SE 6.4, 95% 860 to 886  [row 1: at least 500 is good: met]", lines);
            Assert.Contains("late_of_near_misses  Planner3  covered  755/2301  328 per mille, SE 10.1, 95% 308 to 348  [row 2: more than 500 is good: not_met, beside the players' line]", lines);
            Assert.Contains("retry_won  Greedy  covered_minus_plain  slack 2  -12 per mille, SE 10.0, 95% -32 to 8", lines);
        }

        [Fact]
        public void The_summary_counts_the_boards_where_a_late_fail_is_possible_and_those_a_bot_failed_that_late()
        {
            // A late fail is possible on the 21-vehicle boards, not on the 12-vehicle one; the first board's late fail is in tenth 9.
            BandBoard[] boards =
            {
                Board(couple: 0, board: CoupleBoard.First, facts: new BoardFacts(vehicles: 21, bays: 6, colours: 5, slack: 2), lateTenth: Option.Some(9)),
                Board(couple: 0, board: CoupleBoard.Second, facts: new BoardFacts(vehicles: 21, bays: 6, colours: 5, slack: 2), lateTenth: Option.None<int>()),
                Board(couple: 1, board: CoupleBoard.First, facts: new BoardFacts(vehicles: 12, bays: 5, colours: 4, slack: 1), lateTenth: Option.Some(9)),
            };
            var lines = new GreyboxBotLines(
                PackId.Parse("hand-made").Or(default),
                ReadOnlyArray.CopyOf(boards),
                ReadOnlyArray.Empty<BandFigure>(),
                ReadOnlyArray.Empty<TenthCounts>(),
                ReadOnlyArray.Empty<FailRecordLevels>(),
                RunsPerLevel: 200);

            Assert.Contains(
                "late fails (cleared_permille 700 or more) possible by the count on 2 of 3 boards; some bot run failed that late on 1 of them\n",
                GreyboxBandsReport.Text(lines),
                StringComparison.Ordinal);
        }

        /// <summary>A board whose levels' every profile failed 10 runs in tenth 2, and 5 more in the late tenth given.</summary>
        private static BandBoard Board(int couple, CoupleBoard board, BoardFacts facts, Option<int> lateTenth)
        {
            int[] fails = new int[SimTally.Tenths];
            fails[2] = 10;
            if (lateTenth.TryGet(out int tenth))
            {
                fails[tenth] += 5;
            }

            var tally = new SimTally(
                Runs: 200,
                Won: 200 - fails.Sum(),
                Fails: fails.Sum(),
                NearMisses: 0,
                FailsByTenth: ReadOnlyArray.CopyOf(fails),
                NearMissesByTenth: ReadOnlyArray.CopyOf(new int[SimTally.Tenths]),
                CapacityFails: 0,
                DeductionFails: 0,
                UnknownCauseFails: 0);
            SimReportLevel Level(string id, LevelKind kind) => new(
                LevelId.Parse(id).Or(default),
                new LevelIndex(11),
                kind,
                Option.None<DeductionRung>(),
                Enum.GetValues<BotProfileId>().ToDictionary(profile => profile, _ => tally));
            return new BandBoard(Couple: couple, Board: board, Facts: facts, Covered: Level("hand-a-0011", LevelKind.Think), Plain: Level("hand-b-0011", LevelKind.Plan));
        }

        private static GreyboxBotLines LinesOf(params BandFigure[] figures) => new(
            PackId.Parse("hand-made").Or(default),
            ReadOnlyArray.Empty<BandBoard>(),
            ReadOnlyArray.CopyOf(figures),
            ReadOnlyArray.Empty<TenthCounts>(),
            ReadOnlyArray.Empty<FailRecordLevels>(),
            RunsPerLevel: 200);
    }
}
