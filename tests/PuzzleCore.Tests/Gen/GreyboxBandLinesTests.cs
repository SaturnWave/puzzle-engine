using System;
using System.Collections.Generic;
using System.Linq;
using PuzzleCore.Bot;
using PuzzleCore.Gen;
using PuzzleCore.Jam;
using PuzzleCore.Randomness;
using PuzzleCore.Records;
using PuzzleCore.Search;
using PuzzleCore.Tests.Support;
using Xunit;

namespace PuzzleCore.Tests.Gen
{
    /// <summary>
    /// The greybox bands' bot-side lines (P13's rehearsal, Q95) on the cut greybox: the boards pair each couple's covered and
    /// plain levels across the forms and leave the warm-up out, every figure counts sim's own runs, the band checks sit on
    /// the reference bot's figures only, and files that are not one build's forms are refused. The latest fail a board's
    /// counts allow decides which boards the late-near-miss figure counts.
    /// </summary>
    public sealed class GreyboxBandLinesTests
    {
        private static readonly Lazy<GreyboxBotLines> Lines = new(() =>
            GreyboxBandLines.Of(CutGreybox.Pack, CutGreybox.Files(GreyboxForm.A), CutGreybox.Files(GreyboxForm.B)) is GreyboxBotLinesResult.Computed computed
                ? computed.Lines
                : throw new InvalidOperationException("The cut greybox's files do not give the bands' lines."));

        [Theory]
        [InlineData(21, 6, 5, 857, true)]
        [InlineData(15, 5, 4, 733, true)]
        [InlineData(12, 5, 4, 666, false)]
        [InlineData(24, 4, 6, 916, true)]
        public void The_latest_fail_leaves_two_of_a_colour_to_each_pair_of_bays_and_their_third_on_the_board(int vehicles, int bays, int colours, int latest, bool late)
        {
            var facts = new BoardFacts(vehicles: vehicles, bays: bays, colours: colours, slack: 1);

            Assert.Equal(Option.Some(latest), facts.LatestFailPerMille);
            Assert.Equal(late, facts.LateFailPossible);
        }

        [Fact]
        public void Bays_that_too_few_colours_cannot_fill_never_fail_and_a_board_needs_its_vehicles_in_threes()
        {
            var tooFewColours = new BoardFacts(vehicles: 24, bays: 7, colours: 3, slack: 2);

            Assert.False(tooFewColours.LatestFailPerMille.HasValue);
            Assert.False(tooFewColours.LateFailPossible);
            Assert.Throws<ArgumentOutOfRangeException>(() => new BoardFacts(vehicles: 9, bays: 5, colours: 4, slack: 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => new BoardFacts(vehicles: 9, bays: 0, colours: 3, slack: 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => new BoardFacts(vehicles: 9, bays: 5, colours: 3, slack: -1));
        }

        [Fact]
        public void Each_couples_board_pairs_its_covered_level_in_one_form_with_its_plain_level_in_the_other_and_the_warm_up_is_left_out()
        {
            GreyboxBotLines lines = Lines.Value;
            GreyboxCouple couple = CutGreybox.Build.Couples[0];

            Assert.Equal(new[] { (0, CoupleBoard.First), (0, CoupleBoard.Second) }, lines.Boards.Select(board => (board.Couple, board.Board)));
            Assert.Equal(new[] { "greybox-cli-a-0011", "greybox-cli-b-0012" }, lines.Boards.Select(board => board.Covered.Id.Value));
            Assert.Equal(new[] { "greybox-cli-b-0011", "greybox-cli-a-0012" }, lines.Boards.Select(board => board.Plain.Id.Value));
            Assert.All(lines.Boards, board => Assert.Equal((LevelKind.Think, LevelKind.Plan), (board.Covered.Kind, board.Plain.Kind)));
            foreach ((BandBoard board, BuiltLevel plain) in lines.Boards.Zip(new[] { couple.First.Plain, couple.Second.Plain }))
            {
                Assert.Equal(
                    (plain.Level.VehicleCount, plain.Level.Bays.Value, plain.Level.Vehicles.Select(vehicle => vehicle.Colour).Distinct().Count(), plain.Slack),
                    (board.Facts.Vehicles, board.Facts.Bays, board.Facts.Colours, board.Facts.Slack));
            }

            Assert.Equal(LotSim.RunsPerProfile, lines.RunsPerLevel);
        }

        [Fact]
        public void Every_figure_counts_sims_own_runs_on_the_boards()
        {
            GreyboxBotLines lines = Lines.Value;
            foreach (BotProfileId profile in GreyboxBandLines.Profiles)
            {
                foreach (BandLevels levels in new[] { BandLevels.Covered, BandLevels.Plain })
                {
                    SimRun[][] runs = lines.Boards.Select(board => RunsOf(board.LevelOf(levels).Id, profile)).ToArray();
                    SimRun[][] lateRuns = lines.Boards.Where(board => board.Facts.LateFailPossible).Select(board => RunsOf(board.LevelOf(levels).Id, profile)).ToArray();

                    Assert.Equal(new FigureCounts(runs.Sum(level => level.Count(run => run.EndReason == BotEndReason.Won)), runs.Sum(level => level.Length)), CountsOf("won_of_runs", profile, levels));
                    Assert.Equal(new FigureCounts(runs.Sum(level => level.Count(run => run.IsNearMiss)), runs.Sum(level => level.Count(run => run.Failed))), CountsOf("near_miss_of_fails", profile, levels));
                    Assert.Equal(
                        new FigureCounts(lateRuns.Sum(level => level.Count(run => run.IsNearMiss && run.IsLateFail)), lateRuns.Sum(level => level.Count(run => run.IsNearMiss))),
                        CountsOf("late_of_near_misses", profile, levels));
                    Assert.Equal(
                        new FigureCounts(
                            runs.Sum(level => (long)level.Count(run => run.Failed) * level.Count(run => !run.Failed)),
                            runs.Sum(level => (long)level.Count(run => run.Failed) * (level.Length - 1))),
                        CountsOf("retry_won", profile, levels));
                }
            }

            SimRun[] coveredFails = lines.Boards.SelectMany(board => RunsOf(board.Covered.Id, BotProfileId.Planner3)).Where(run => run.Failed).ToArray();
            Assert.Equal(new FigureCounts(coveredFails.Count(run => run.Cause.TryGet(out PuzzleCore.Play.FailCause? cause) && cause is PuzzleCore.Play.FailCause.Deduction), coveredFails.Length), CountsOf("deduction_of_fails", BotProfileId.Planner3, BandLevels.Covered));
            Assert.Equal(new FigureCounts(coveredFails.Count(run => run.Cause.TryGet(out PuzzleCore.Play.FailCause? cause) && cause is PuzzleCore.Play.FailCause.Capacity), coveredFails.Length), CountsOf("capacity_of_fails", BotProfileId.Planner3, BandLevels.Covered));
        }

        [Fact]
        public void A_difference_is_the_covered_figure_minus_the_plain_one_with_their_variances_added()
        {
            foreach (BandFigure difference in Lines.Value.Figures.Where(figure => figure.Levels == BandLevels.CoveredMinusPlain))
            {
                BandFigure covered = Single(difference.Measure, difference.Profile, BandLevels.Covered, difference.Slack);
                BandFigure plain = Single(difference.Measure, difference.Profile, BandLevels.Plain, difference.Slack);

                Assert.Equal(BandStatistics.Difference(covered.Estimate, plain.Estimate), difference.Estimate);
                Assert.False(difference.Counts.HasValue);
            }
        }

        [Fact]
        public void The_band_checks_sit_on_the_reference_bots_figures_with_q95s_lines()
        {
            GreyboxBotLines lines = Lines.Value;
            BandFigure nearMiss = Single("near_miss_of_fails", BotProfileId.Planner3, BandLevels.Covered, Option.None<int>());
            BandFigure late = Single("late_of_near_misses", BotProfileId.Planner3, BandLevels.Covered, Option.None<int>());

            Assert.Equal(
                new[] { ("1", 500, GoodWhen.AtLeast, false), ("5", 300, GoodWhen.AtLeast, false) },
                nearMiss.Checks.Select(check => (check.Band, check.Line.PerMille, check.Line.GoodWhen, check.BesidePlayers)));
            Assert.Equal(new[] { ("2", 500, GoodWhen.AtLeast, true) }, late.Checks.Select(check => (check.Band, check.Line.PerMille, check.Line.GoodWhen, check.BesidePlayers)));
            foreach (BandLevels levels in new[] { BandLevels.Covered, BandLevels.Plain })
            {
                BandFigure retry = Single("retry_won", BotProfileId.Planner3, levels, Option.None<int>());
                Assert.Equal(new[] { ("4", 800, GoodWhen.AtMost, true) }, retry.Checks.Select(check => (check.Band, check.Line.PerMille, check.Line.GoodWhen, check.BesidePlayers)));
            }

            Assert.All(lines.Figures.SelectMany(figure => figure.Checks.Select(check => (figure, check))), pair => Assert.Equal(pair.check.Line.VerdictOn(pair.figure.Estimate), pair.check.Verdict));
            Assert.Equal(5, lines.Figures.Sum(figure => figure.Checks.Count));
            Assert.All(lines.Figures.Where(figure => !figure.Checks.IsEmpty), figure => Assert.Equal(BotProfileId.Planner3, figure.Profile));
        }

        [Fact]
        public void The_reference_bots_near_misses_are_also_counted_at_each_slack_of_the_boards()
        {
            GreyboxBotLines lines = Lines.Value;
            foreach (int slack in lines.Boards.Select(board => board.Facts.Slack).Distinct())
            {
                SimRun[] fails = lines.Boards.Where(board => board.Facts.Slack == slack).SelectMany(board => RunsOf(board.Covered.Id, BotProfileId.Planner3)).Where(run => run.Failed).ToArray();

                Assert.Equal(new FigureCounts(fails.Count(run => run.IsNearMiss), fails.Length), Single("near_miss_of_fails", BotProfileId.Planner3, BandLevels.Covered, Option.Some(slack)).Counts.Or(new FigureCounts(-1, -1)));
            }
        }

        [Fact]
        public void The_tenths_and_the_fail_records_count_sims_runs()
        {
            GreyboxBotLines lines = Lines.Value;
            foreach (TenthCounts tenths in lines.Tenths)
            {
                SimRun[] fails = lines.Boards.SelectMany(board => RunsOf(board.LevelOf(tenths.Levels).Id, tenths.Profile)).Where(run => run.Failed).ToArray();

                Assert.Equal(Enumerable.Range(0, 10).Select(tenth => fails.Count(run => run.Cleared.Value / 100 == tenth)), tenths.Fails);
                Assert.Equal(Enumerable.Range(0, 10).Select(tenth => fails.Count(run => run.IsNearMiss && run.Cleared.Value / 100 == tenth)), tenths.NearMisses);
            }

            Assert.Equal(GreyboxBandLines.Profiles.Count * 2, lines.Tenths.Count);
            Assert.Equal(
                GreyboxBuild.Forms.Select(form => new FailRecordLevels(
                    CutGreybox.Sim(form).Pack,
                    CutGreybox.Sim(form).Simulated.Count(level => level.Profiles.Single(profile => profile.Profile.Id == BotProfileId.Planner3).Fails > 0),
                    CutGreybox.FormLength)),
                lines.FailRecords);
        }

        [Fact]
        public void Files_that_are_not_one_builds_two_forms_are_refused()
        {
            GreyboxFormFiles formA = CutGreybox.Files(GreyboxForm.A);
            GreyboxFormFiles formB = CutGreybox.Files(GreyboxForm.B);

            Assert.Equal(
                "form greybox-cli-a: the pack or presentation file is another pack's",
                Assert.IsType<GreyboxBotLinesResult.Invalid>(GreyboxBandLines.Of(CutGreybox.Pack, formB, formA)).Problem);
            Assert.Equal(
                "form greybox-cli-a: slot 0 is not the same level in the pack, its presentation file and sim's report",
                Assert.IsType<GreyboxBotLinesResult.Invalid>(GreyboxBandLines.Of(CutGreybox.Pack, formA with { Sim = formB.Sim }, formB)).Problem);
            Assert.Equal(
                "form greybox-cli-b: the pack, its presentation file and sim's report do not hold the same levels",
                Assert.IsType<GreyboxBotLinesResult.Invalid>(GreyboxBandLines.Of(CutGreybox.Pack, formA, formB with { Sim = new SimReport(ReadOnlyArray.CopyOf(formB.Sim.Levels.Take(12))) })).Problem);
        }

        private static SimRun[] RunsOf(LevelId level, BotProfileId profile) =>
            GreyboxBuild.Forms.SelectMany(form => CutGreybox.Sim(form).Simulated)
                .Single(simulated => simulated.Id == level)
                .Profiles.Single(runs => runs.Profile.Id == profile).Runs.ToArray();

        private static BandFigure Single(string measure, BotProfileId profile, BandLevels levels, Option<int> slack) =>
            Lines.Value.Figures.Single(figure => figure.Measure == measure && figure.Profile == profile && figure.Levels == levels && figure.Slack.Equals(slack));

        private static FigureCounts CountsOf(string measure, BotProfileId profile, BandLevels levels) =>
            Single(measure, profile, levels, Option.None<int>()).Counts.TryGet(out FigureCounts? counts)
                ? counts
                : throw new InvalidOperationException("A covered or plain figure has its counts.");
    }
}
