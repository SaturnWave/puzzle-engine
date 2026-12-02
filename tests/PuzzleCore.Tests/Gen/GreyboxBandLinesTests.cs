using System;
using System.Collections.Generic;
using System.Linq;
using PuzzleCore.Bot;
using PuzzleCore.Gen;
using PuzzleCore.Jam;
using PuzzleCore.Packs;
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
        [InlineData(20, 12, 6, 700, true)]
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
        public void Late_near_misses_are_those_in_tenths_7_to_9()
        {
            SimTally tally = Tally(won: 100, nearMissesByTenth: new[] { 0, 0, 1, 2, 3, 4, 5, 6, 7, 8 }, failsByTenth: new[] { 0, 0, 2, 3, 4, 5, 6, 7, 8, 9 }, deduction: 0);

            Assert.Equal(21, tally.LateNearMisses);
            Assert.Equal(24, tally.LateFails);
        }

        [Fact]
        public void Hand_made_boards_give_their_counts_and_the_late_figure_counts_only_boards_where_a_late_fail_is_possible()
        {
            // Board 0 allows a late fail (21 vehicles, 6 bays), board 1 does not (12 vehicles, 5 bays), though its near misses
            // are put in tenth 7 here: the late figure must leave them out.
            SimTally lateCovered = Tally(won: 150, nearMissesByTenth: new[] { 0, 0, 10, 0, 10, 0, 0, 15, 5, 0 }, failsByTenth: new[] { 0, 0, 12, 0, 14, 0, 0, 18, 6, 0 }, deduction: 20);
            SimTally latePlain = Tally(won: 160, nearMissesByTenth: new[] { 0, 0, 10, 0, 10, 0, 0, 10, 0, 0 }, failsByTenth: new[] { 0, 0, 10, 0, 10, 0, 0, 20, 0, 0 }, deduction: 0);
            SimTally earlyCovered = Tally(won: 100, nearMissesByTenth: new[] { 0, 0, 40, 0, 30, 0, 0, 10, 0, 0 }, failsByTenth: new[] { 0, 0, 50, 0, 40, 0, 0, 10, 0, 0 }, deduction: 30);
            SimTally earlyPlain = Tally(won: 120, nearMissesByTenth: new[] { 0, 0, 40, 0, 20, 0, 0, 0, 0, 0 }, failsByTenth: new[] { 0, 0, 50, 0, 30, 0, 0, 0, 0, 0 }, deduction: 0);
            BandBoard[] boards =
            {
                new(Couple: 0, Board: CoupleBoard.First, Facts: new BoardFacts(vehicles: 21, bays: 6, colours: 5, slack: 2), Covered: Level("hand-a-0011", lateCovered, LevelKind.Think), Plain: Level("hand-b-0011", latePlain, LevelKind.Plan)),
                new(Couple: 0, Board: CoupleBoard.Second, Facts: new BoardFacts(vehicles: 12, bays: 5, colours: 4, slack: 1), Covered: Level("hand-b-0012", earlyCovered, LevelKind.Think), Plain: Level("hand-a-0012", earlyPlain, LevelKind.Plan)),
            };

            ReadOnlyArray<BandFigure> figures = GreyboxBandLines.FiguresOf(boards);
            FigureCounts Counts(string measure, BandLevels levels, int? slack = null) =>
                figures.Single(figure => figure.Measure == measure && figure.Profile == BotProfileId.Planner3 && figure.Levels == levels
                    && figure.Slack.Equals(slack is int value ? Option.Some(value) : Option.None<int>())).Counts.Or(new FigureCounts(-1, -1));

            Assert.Equal(new FigureCounts(250, 400), Counts("won_of_runs", BandLevels.Covered));
            Assert.Equal(new FigureCounts(120, 150), Counts("near_miss_of_fails", BandLevels.Covered));
            Assert.Equal(new FigureCounts(90, 120), Counts("near_miss_of_fails", BandLevels.Plain));
            Assert.Equal(new FigureCounts(20, 40), Counts("late_of_near_misses", BandLevels.Covered));
            Assert.Equal(new FigureCounts(10, 30), Counts("late_of_near_misses", BandLevels.Plain));
            Assert.Equal(new FigureCounts((50L * 150) + (100L * 100), (50L * 199) + (100L * 199)), Counts("retry_won", BandLevels.Covered));
            Assert.Equal(new FigureCounts(50, 150), Counts("deduction_of_fails", BandLevels.Covered));
            Assert.Equal(new FigureCounts(80, 100), Counts("near_miss_of_fails", BandLevels.Covered, slack: 1));
            Assert.Equal(new FigureCounts(40, 50), Counts("near_miss_of_fails", BandLevels.Covered, slack: 2));
            Assert.Equal(new[] { 1, 2 }, figures.Where(figure => figure.Slack.HasValue).Select(figure => figure.Slack.Or(-1)).Distinct());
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
            Assert.Equal(new[] { ("2", 500, GoodWhen.Above, true) }, late.Checks.Select(check => (check.Band, check.Line.PerMille, check.Line.GoodWhen, check.BesidePlayers)));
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
                    Form: CutGreybox.Sim(form).Pack,
                    Levels: CutGreybox.Sim(form).Simulated.Count(level => level.Profiles.Single(profile => profile.Profile.Id == BotProfileId.Planner3).Fails > 0),
                    Of: CutGreybox.FormLength)),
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
                "form greybox-cli-b: the pack, its presentation file, sim's report and the levels sim played do not hold the same levels",
                Assert.IsType<GreyboxBotLinesResult.Invalid>(GreyboxBandLines.Of(CutGreybox.Pack, formA, formB with { Sim = new SimReport(ReadOnlyArray.CopyOf(formB.Sim.Levels.Take(12))) })).Problem);

            // A presentation file whose slot 3 carries slot 4's fingerprint grades another level than the pack's.
            ReadOnlyArray<PresentationLevel> levels = formA.Presentation.Levels;
            var otherGrades = new PresentationFile(
                formA.Presentation.Game,
                formA.Presentation.Pack,
                ReadOnlyArray.CopyOf(levels.Select((level, slot) => slot == 3 ? level with { Fingerprint = levels[4].Fingerprint } : level)));
            Assert.Equal(
                "form greybox-cli-a: slot 3 is not the same level in the pack, its presentation file and sim's report",
                Assert.IsType<GreyboxBotLinesResult.Invalid>(GreyboxBandLines.Of(CutGreybox.Pack, formA with { Presentation = otherGrades }, formB)).Problem);

            // A level whose kind alone differs in sim's report.
            SimReport otherKind = new(ReadOnlyArray.CopyOf(formA.Sim.Levels.Select((level, slot) => slot == 0 ? level with { Kind = LevelKind.Think } : level)));
            Assert.Equal(
                "form greybox-cli-a: slot 0 is not the same level in the pack, its presentation file and sim's report",
                Assert.IsType<GreyboxBotLinesResult.Invalid>(GreyboxBandLines.Of(CutGreybox.Pack, formA with { Sim = otherKind }, formB)).Problem);

            // sim played another level at slot 0 than the pack holds: another build of the same pack id.
            ReadOnlyArray<string> otherPlayed = ReadOnlyArray.CopyOf(formA.PlayedTexts.Select((text, slot) => slot == 0 ? formA.PlayedTexts[1] : text));
            Assert.Equal(
                "form greybox-cli-a: slot 0's level in sim's folder is not the pack's: sim played another build",
                Assert.IsType<GreyboxBotLinesResult.Invalid>(GreyboxBandLines.Of(CutGreybox.Pack, formA with { PlayedTexts = otherPlayed }, formB)).Problem);
        }

        [Fact]
        public void A_couples_two_levels_must_be_one_board_and_every_level_must_have_the_same_runs()
        {
            GreyboxFormFiles formA = CutGreybox.Files(GreyboxForm.A);
            GreyboxFormFiles formB = CutGreybox.Files(GreyboxForm.B);

            // Form B's plain slot 11 replaced, in every file, by form A's plain slot 12: another board of the couple.
            PackLevel other = formA.Pack.Levels[12];
            PackFile pack = new(
                game: formB.Pack.Game,
                pack: formB.Pack.Pack,
                packVersion: formB.Pack.PackVersion,
                rulesVersion: formB.Pack.RulesVersion,
                generatorVersion: formB.Pack.GeneratorVersion,
                levels: ReadOnlyArray.CopyOf(formB.Pack.Levels.Select(level => level.Slot.Value == 11 ? level with { Fingerprint = other.Fingerprint, Text = other.Text } : level)),
                retired: formB.Pack.Retired);
            var grades = new PresentationFile(
                formB.Presentation.Game,
                formB.Presentation.Pack,
                ReadOnlyArray.CopyOf(formB.Presentation.Levels.Select(level => level.Slot.Value == 11 ? level with { Fingerprint = other.Fingerprint, Grade = formA.Presentation.Levels[12].Grade } : level)));
            GreyboxFormFiles otherBoard = formB with
            {
                Pack = pack,
                Presentation = grades,
                PlayedTexts = ReadOnlyArray.CopyOf(formB.PlayedTexts.Select((text, slot) => slot == 11 ? other.Text : text)),
            };

            Assert.Equal(
                "slot 11's two levels are not one board: the plain text is not the covered one without its covers and tags, or the two differ in slack",
                Assert.IsType<GreyboxBotLinesResult.Invalid>(GreyboxBandLines.Of(CutGreybox.Pack, formA, otherBoard)).Problem);

            // One profile with a run fewer on one board.
            SimReport fewerRuns = new(ReadOnlyArray.CopyOf(formA.Sim.Levels.Select((level, slot) => slot == 11
                ? level with { Profiles = level.Profiles.ToDictionary(pair => pair.Key, pair => pair.Key == BotProfileId.Greedy ? pair.Value with { Runs = pair.Value.Runs - 1 } : pair.Value) }
                : level)));
            Assert.Equal(
                "the profiles' runs differ between levels, or are fewer than two a level",
                Assert.IsType<GreyboxBotLinesResult.Invalid>(GreyboxBandLines.Of(CutGreybox.Pack, formA with { Sim = fewerRuns }, formB)).Problem);
        }

        /// <summary>A profile's tally of 200 runs with these wins and fails, its fails' causes all Capacity but the Deduction count.</summary>
        private static SimTally Tally(int won, int[] nearMissesByTenth, int[] failsByTenth, int deduction) => new(
            Runs: 200,
            Won: won,
            Fails: failsByTenth.Sum(),
            NearMisses: nearMissesByTenth.Sum(),
            FailsByTenth: ReadOnlyArray.CopyOf(failsByTenth),
            NearMissesByTenth: ReadOnlyArray.CopyOf(nearMissesByTenth),
            CapacityFails: failsByTenth.Sum() - deduction,
            DeductionFails: deduction,
            UnknownCauseFails: 0);

        /// <summary>A level whose every profile has the same tally.</summary>
        private static SimReportLevel Level(string id, SimTally tally, LevelKind kind) => new(
            LevelId.Parse(id).Or(default),
            new LevelIndex(11),
            kind,
            Option.None<DeductionRung>(),
            Enum.GetValues<BotProfileId>().ToDictionary(profile => profile, _ => tally));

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
