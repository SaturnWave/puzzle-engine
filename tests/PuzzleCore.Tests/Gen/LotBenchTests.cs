using System;
using System.Collections.Generic;
using System.Linq;
using PuzzleCore.Bot;
using PuzzleCore.Bot.Jam;
using PuzzleCore.Gen;
using PuzzleCore.Jam;
using PuzzleCore.Play;
using PuzzleCore.Randomness;
using PuzzleCore.Records;
using PuzzleCore.Rules;
using PuzzleCore.Search;
using PuzzleCore.Tests.Jam;
using PuzzleCore.Tests.Support;
using Xunit;

namespace PuzzleCore.Tests.Gen
{
    /// <summary>
    /// The bench (P9, TC16): its pack sits at the content caps, its fail positions are each failing bot's first failed run,
    /// and every sample's answer and node count match what the engine's own calls give.
    /// </summary>
    public sealed class LotBenchTests
    {
        private static readonly NodeBudget Ample = new(20_000_000);

        [Fact]
        public void The_bench_plan_puts_every_slot_at_the_content_caps_and_takes_every_combination()
        {
            var covered = new HashSet<string>(StringComparer.Ordinal);
            var plain = new HashSet<string>(StringComparer.Ordinal);
            for (int index = 0; index < 2 * LotBenchPlan.CycleSlots; index++)
            {
                var slot = new LevelIndex(index);
                LotPlan plan = LotBenchPlan.For(slot);
                Option<CoverPlan> covers = LotBenchPlan.CoversFor(slot);

                Assert.Equal((8, 8, 8, 0), (plan.Width, plan.Height, plan.Sets, plan.MinSlack));
                Assert.Equal(index % 2 == 1, covers.HasValue);
                if (index % LotBenchPlan.CycleSlots >= LotBenchPlan.CoreSlots)
                {
                    continue;
                }

                Assert.Equal((3, 250, 3, 450), (plan.MaxSlack, plan.VanShare.Value, plan.Pillars, plan.MinBlocked.Value));
                Assert.InRange(plan.Bays, 5, 7);
                Assert.InRange(plan.Colours, 5, 6);
                string shape = plan.Bays.ToString(System.Globalization.CultureInfo.InvariantCulture) + "/" + plan.Colours.ToString(System.Globalization.CultureInfo.InvariantCulture);
                if (covers.TryGet(out CoverPlan? cover))
                {
                    Assert.Equal(5, cover.Covers);
                    covered.Add(shape + "/" + ContractNames.Of(cover.Rung));
                }
                else
                {
                    plain.Add(shape);
                }
            }

            Assert.Equal(3 * 2 * 3, covered.Count);
            Assert.Equal(3 * 2, plain.Count);
        }

        [Fact]
        public void After_its_core_the_bench_plan_takes_each_setting_the_campaign_has_outside_it_plain_and_at_every_rung()
        {
            // P10's gate: 4 bays, and the colours, van shares, pillars and interlock gates of the campaign's 5x5, 6x6 and 7x7
            // boards, each value at the caps (CampaignPlanTests checks that every value the campaign takes is one of these
            // or the core's; the campaign's own combinations and tag families are measured by the gate run on its levels).
            var outside = new[]
            {
                (Bays: 4, Colours: 5, MaxSlack: 1, Vans: 250, Pillars: 3, Interlock: 450),
                (Bays: 5, Colours: 3, MaxSlack: 2, Vans: 0, Pillars: 0, Interlock: 300),
                (Bays: 5, Colours: 3, MaxSlack: 2, Vans: 150, Pillars: 1, Interlock: 400),
                (Bays: 5, Colours: 4, MaxSlack: 2, Vans: 200, Pillars: 2, Interlock: 500),
            };
            Assert.Equal(LotBenchPlan.CoreSlots + (outside.Length * 6), LotBenchPlan.CycleSlots);

            for (int setting = 0; setting < outside.Length; setting++)
            {
                var shapes = Enumerable.Range(LotBenchPlan.CoreSlots + (setting * 6), 6)
                    .Select(index => LotBenchPlan.ShapeOf(new LevelIndex(index + LotBenchPlan.CycleSlots)))
                    .ToArray();

                Assert.All(shapes, shape => Assert.Equal(
                    outside[setting],
                    (shape.Plan.Bays, shape.Plan.Colours, shape.Plan.MaxSlack, shape.Plan.VanShare.Value, shape.Plan.Pillars, shape.Plan.MinBlocked.Value)));
                Assert.Equal(
                    new[] { Option.None<DeductionRung>(), Option.Some(DeductionRung.D1), Option.None<DeductionRung>(), Option.Some(DeductionRung.D2), Option.None<DeductionRung>(), Option.Some(DeductionRung.D3) },
                    shapes.Select(shape => shape.Rung));
            }

            Assert.Equal((3 * 2 * 4) + (outside.Length * 4), LotBenchPlan.Shapes.Count);
        }

        [Fact]
        public void A_built_bench_level_is_an_eight_by_eight_lot_with_24_vehicles_and_five_covers_when_covered()
        {
            BenchBuild build = LotBench.Build(8);

            Assert.Equal(8, build.Slots);
            Assert.Equal(8, build.Levels.Count + build.Rejected.Count);
            Assert.True(build.Levels.Count >= 4, "Too few bench levels were built to check.");
            foreach (BenchLevel level in build.Levels)
            {
                LotLevel lot = level.Built.Level;
                Assert.Equal((8, 8, 24), (lot.Size.Width, lot.Size.Height, lot.VehicleCount));
                Assert.Equal(level.Slot.Value % 2 == 1 ? 5 : 0, CountOf(lot.CoveredAtStartMask));
                Assert.Equal(LevelId.For(LotBenchPlan.Pack, level.Slot).Or(default), level.Id);
            }
        }

        [Fact]
        public void A_fail_position_is_each_failing_bots_first_failed_run_in_level_then_bot_order()
        {
            BenchBuild build = LotBench.Build(4);
            ReadOnlyArray<BenchFail> fails = LotBench.FailsOf(build.Levels);

            Assert.NotEmpty(fails);
            var order = fails.Select(fail => (fail.Level.Slot.Value, LotBench.FailingProfiles.ToList().IndexOf(fail.Profile))).ToList();
            Assert.Equal(order.OrderBy(key => key.Item1).ThenBy(key => key.Item2).ToList(), order);
            Assert.Equal(order.Count, order.Distinct().Count());
            foreach (BenchFail fail in fails)
            {
                Assert.IsType<Outcome.Failed>(fail.Attempt.Outcome);
                Assert.Equal(fail.Moves.Count, fail.Attempt.Moves.Value);
            }

            // The first fail's earlier runs all win: it is the first failed run of its bot.
            BenchFail first = fails[0];
            for (int run = 0; run < first.Run; run++)
            {
                LotLevel lot = first.Level.Built.Level;
                BotRun<LotState, Exit, ExitRejection> played = BotRunner.Run(
                    new JamRules(lot), LotState.Start(lot), first.Profile, LotBots.PolicyFor(first.Profile, first.Level.Built),
                    BotStreams.For(LotBenchPlan.Pack, first.Level.Slot, first.Profile, run), LotBots.MoveCapFor(lot));
                Assert.IsNotType<Outcome.Failed>(played.Attempt.Outcome);
            }
        }

        [Fact]
        public void A_peak_par_sample_solves_once_for_each_bay_count_up_to_the_levels_peak_par()
        {
            // With the bench's levels, a campaign level with slack 0, whose PeakPar is its own bay count: the last one tried.
            PackId campaign = PackId.Parse("campaign-jam").Or(default);
            BenchLevel noSlack = Enumerable.Range(30, 70)
                .Select(slot => (Slot: new LevelIndex(slot), Result: LotPackBuilder.Build(campaign, new LevelIndex(slot), Plans.Golden)))
                .Where(built => built.Result is BuildResult.Built { Level.Slack: 0 })
                .Select(built => new BenchLevel(built.Slot, LevelId.For(campaign, built.Slot).Or(default), ((BuildResult.Built)built.Result).Level))
                .First();
            List<BenchLevel> levels = LotBench.Build(6).Levels.Append(noSlack).ToList();
            ReadOnlyArray<BenchSample> samples = LotBench.PeakParSamples(levels);

            Assert.Equal(levels.Count, samples.Count);
            for (int index = 0; index < samples.Count; index++)
            {
                BenchLevel level = levels[index];
                BenchSample sample = samples[index];
                IReadOnlyList<int> solves = Enumerable.Range(LotSolver.SetSize, level.Built.PeakPar.Value - LotSolver.SetSize + 1)
                    .Select(bays => LotSolver.SolveMeasured(level.Built.Level, new CapacityCount(bays), Ample).Nodes.Value)
                    .ToList();

                Assert.Equal((level.Id, BenchCheck.PeakPar, BenchAnswer.Found, false), (sample.Level, sample.Check, sample.Answer, sample.RanOut));
                Assert.Equal(solves.Count, sample.Solves);
                Assert.Equal(solves.Sum(), sample.Nodes.Value);
                Assert.Equal(solves.Max(), sample.LargestSolve.Value);
            }
        }

        [Fact]
        public void A_uniqueness_sample_counts_exactly_the_nodes_the_check_needs()
        {
            BenchBuild build = LotBench.Build(6);
            List<BenchLevel> covered = build.Levels.Where(level => level.Built.Level.CoveredAtStartMask != 0).ToList();
            ReadOnlyArray<BenchSample> samples = LotBench.UniquenessSamples(build.Levels);
            ReadOnlyArray<BenchSample> grades = LotBench.GradeSamples(build.Levels);

            Assert.NotEmpty(covered);
            Assert.Equal(covered.Select(level => level.Id), samples.Select(sample => sample.Level));
            Assert.Equal(covered.Select(level => level.Id), grades.Select(sample => sample.Level));
            Assert.All(grades, grade => Assert.Equal(BenchAnswer.Graded, grade.Answer));
            for (int index = 0; index < covered.Count; index++)
            {
                var clues = new LotClues(covered[index].Built.Level);
                int nodes = samples[index].Nodes.Value;

                Assert.Equal((BenchAnswer.Unique, 1), (samples[index].Answer, samples[index].Solves));
                Assert.IsType<Uniqueness.Unique>(UniquenessCheck.Run(clues, new NodeBudget(nodes)));
                Assert.IsType<Uniqueness.BudgetExceeded>(UniquenessCheck.Run(clues, new NodeBudget(nodes - 1)));
            }
        }

        [Fact]
        public void The_fail_samples_answer_as_the_fail_analysis_does_with_a_plain_solver()
        {
            BenchBuild build = LotBench.Build(4);
            ReadOnlyArray<BenchFail> fails = LotBench.FailsOf(build.Levels);
            ReadOnlyArray<BenchSample> nearMisses = LotBench.NearMissSamples(fails);
            ReadOnlyArray<BenchSample> reaches = LotBench.RewindReachSamples(fails);
            ReadOnlyArray<BenchSample> causes = LotBench.FailCauseSamples(fails);

            Assert.Equal(fails.Count, nearMisses.Count);
            Assert.Equal(fails.Count, reaches.Count);
            Assert.Equal(fails.Count, causes.Count);
            for (int index = 0; index < fails.Count; index++)
            {
                BenchFail fail = fails[index];
                var solver = new LotPositionSolver(fail.Level.Built.Level);
                FailCause cause = FailAnalysis.CauseOf(fail.Attempt, solver, new LotHiddenMoveCheck(fail.Level.Built.Level), Ample);

                Assert.Equal(SimNames.Of(FailAnalysis.NearMissOf(fail.Attempt, solver, Ample)), LotBenchFiles.NameOf(nearMisses[index].Answer));
                Assert.Equal(FailAnalysis.RewindReachOf(fail.Attempt, solver, Ample).ToString(), LotBenchFiles.NameOf(reaches[index].Answer));
                Assert.Equal(SimNames.Of(cause), LotBenchFiles.NameOf(causes[index].Answer));
                Assert.All(new[] { nearMisses[index], reaches[index], causes[index] }, sample =>
                {
                    Assert.Equal(fail.Level.Id, sample.Level);
                    Assert.Equal(Option.Some(new BenchRun(fail.Profile.Id, fail.Run)), sample.Run);
                    Assert.False(sample.RanOut);
                    Assert.InRange(sample.LargestSolve.Value, 0, sample.Nodes.Value);
                });
                Assert.InRange(nearMisses[index].Solves, 0, 1);
                Assert.InRange(reaches[index].Solves, 0, 1);
            }
        }

        [Fact]
        public void A_fail_sample_counts_every_solve_the_analysis_asks_for_and_the_largest_of_them()
        {
            BenchBuild build = LotBench.Build(4);
            ReadOnlyArray<BenchFail> fails = LotBench.FailsOf(build.Levels);
            ReadOnlyArray<BenchSample> nearMisses = LotBench.NearMissSamples(fails);
            ReadOnlyArray<BenchSample> reaches = LotBench.RewindReachSamples(fails);
            ReadOnlyArray<BenchSample> causes = LotBench.FailCauseSamples(fails);

            for (int index = 0; index < fails.Count; index++)
            {
                BenchFail fail = fails[index];
                LotLevel level = fail.Level.Built.Level;
                var nearMiss = new RecordingSolver(level);
                var reach = new RecordingSolver(level);
                var cause = new RecordingSolver(level);
                FailAnalysis.NearMissOf(fail.Attempt, nearMiss, Ample);
                FailAnalysis.RewindReachOf(fail.Attempt, reach, Ample);
                FailAnalysis.CauseOf(fail.Attempt, cause, new LotHiddenMoveCheck(level), Ample);

                Assert.Equal(Counts(level, nearMiss), (nearMisses[index].Solves, nearMisses[index].Nodes.Value, nearMisses[index].LargestSolve.Value));
                Assert.Equal(Counts(level, reach), (reaches[index].Solves, reaches[index].Nodes.Value, reaches[index].LargestSolve.Value));
                Assert.Equal(Counts(level, cause), (causes[index].Solves, causes[index].Nodes.Value, causes[index].LargestSolve.Value));
            }

            Assert.Contains(causes, sample => sample.Solves > 1);
        }

        [Fact]
        public void The_bench_measures_the_same_nodes_on_every_run()
        {
            string First() => LotBenchFiles.Csv(Measured(LotBench.Build(4)));

            Assert.Equal(First(), First());
        }

        [Fact]
        public void Every_check_has_its_default_budget_and_its_own_name()
        {
            BenchCheck[] checks = Enum.GetValues<BenchCheck>();

            Assert.Equal(checks, LotBench.Checks.ToArray());
            Assert.Equal(new[] { "peakPar", "grade", "uniqueness", "nearMiss", "rewindReach", "failCause" }, checks.Select(LotBench.NameOf));
            Assert.Equal(
                new[] { LotBudgets.PeakPar, LotBudgets.Clues, LotBudgets.Clues, LotBudgets.NearMiss, LotBudgets.RewindReach, LotBudgets.FailCausePerEntry },
                checks.Select(LotBench.DefaultBudgetFor).ToArray());
        }

        [Fact]
        public void A_bench_build_counts_the_builders_budgeted_solves_and_names_the_shapes_it_missed()
        {
            BenchBuild build = LotBench.Build(8);

            Assert.True(build.Budgets.PeakParSolves >= build.Levels.Count, "Fewer PeakPar solves than built levels.");
            Assert.True(build.Budgets.Clues.Checks > 0, "The coverer ran no check.");
            Assert.Equal((0, 0, 0), (build.Budgets.PeakParOverruns, build.Budgets.Clues.Overruns, build.Budgets.GeneratorFaults));
            Assert.Equal(
                LotBenchPlan.Shapes.Where(shape => !build.Levels.Any(level => LotBenchPlan.ShapeOf(level.Slot) == shape)),
                build.MissingShapes);
            Assert.True(build.MissingShapes.Count >= LotBenchPlan.Shapes.Count - 8, "Eight slots built more shapes than they hold.");
        }

        [Fact]
        public void The_builders_budget_counts_take_the_tries_that_reached_peak_par_and_the_coverers_checks()
        {
            BuiltLevel level = Assert.IsType<BuildResult.Built>(LotGateRun.Build(PackId.Parse("campaign-jam").Or(default), Plans.Golden, 1)[0].Result).Level;
            BuildResult[] results =
            {
                new BuildResult.Rejected(BuildFailure.PlainRejected)
                {
                    FailedPlainTries = ReadOnlyArray.Of(TryFailure.NoPlacement, TryFailure.SolverBudget, TryFailure.SlackOutOfBand, TryFailure.LoaderRejected),
                },
                new BuildResult.Rejected(BuildFailure.CoverRejected) { FailedPlainTries = ReadOnlyArray.Of(TryFailure.NotNovel), ClueChecks = new ClueChecks(7, 1) },
                new BuildResult.Built(level)
                {
                    FailedPlainTries = ReadOnlyArray.Of(TryFailure.TooFewBlocked, TryFailure.WitnessUnsolvable),
                    ClueChecks = new ClueChecks(5, 0),
                },
            };

            // Reached the solve: SolverBudget and SlackOutOfBand; NotNovel and the cover-rejected slot's own success;
            // WitnessUnsolvable and the built slot's success. Faults: LoaderRejected and WitnessUnsolvable.
            Assert.Equal(new BuildBudgets(6, 1, new ClueChecks(12, 1), 2), BuildBudgets.Of(results));
        }

        [Fact]
        public void An_overrun_is_a_full_solve_below_peak_par_that_runs_out_of_its_budget()
        {
            // A level whose PeakPar is two or more above the set size has several solves below it, of which only the first
            // that runs out is its overrun: with a one-node budget, the solve at the set size. Slot 21 is the bench pack's
            // first level with a PeakPar of 5.
            BenchBuild build = LotBench.Build(22);
            var tiny = new NodeBudget(1);

            ReadOnlyArray<BenchOverrun> overruns = LotBench.OverrunsOf(build.Levels, tiny);

            Assert.Contains(build.Levels, level => level.Built.PeakPar.Value >= LotSolver.SetSize + 2);
            Assert.Equal(build.Levels.Count(level => level.Built.PeakPar.Value > LotSolver.SetSize), overruns.Count);
            Assert.Equal(overruns.Count, overruns.Select(overrun => overrun.Level.Slot).Distinct().Count());
            Assert.All(overruns, overrun =>
            {
                Assert.Equal(LotSolver.SetSize, overrun.Bays.Value);
                Assert.IsType<SolveResult<Exit>.BudgetExceeded>(LotSolver.Solve(overrun.Level.Built.Level, overrun.Bays, overrun.Budget));
            });
            Assert.Empty(LotBench.OverrunsOf(build.Levels, Ample));
        }

        [Fact]
        public void The_rewind_fallback_is_needed_only_where_a_shorter_rewind_wins_within_the_budget_the_longest_runs_out_of()
        {
            BenchBuild build = LotBench.Build(12);
            ReadOnlyArray<BenchFail> fails = LotBench.FailsOf(build.Levels);
            Option<(BenchFail Fail, int Budget)> planted = Option.None<(BenchFail, int)>();
            foreach (BenchFail fail in fails)
            {
                if (!planted.HasValue)
                {
                    planted = FallbackCase(fail);
                }
            }

            Assert.True(planted.TryGet(out (BenchFail Fail, int Budget) found), "No fail position has a shorter rewind that wins with fewer nodes than the longest.");
            Assert.Equal(1, LotBench.RewindFallbackCases(new[] { found.Fail }, new NodeBudget(found.Budget)));
            Assert.Equal(0, LotBench.RewindFallbackCases(fails, Ample));

            // With one node the longest rewind runs out too, but no shorter rewind wins within it: the fallback could not help.
            Assert.Equal(0, LotBench.RewindFallbackCases(new[] { found.Fail }, new NodeBudget(1)));
        }

        [Fact]
        public void A_check_that_runs_out_answers_budget_exceeded_or_unknown()
        {
            var nodes = new NodeCount(7);

            Assert.Equal(
                new[] { BenchAnswer.BudgetExceeded, BenchAnswer.BudgetExceeded, BenchAnswer.BudgetExceeded, BenchAnswer.Unknown, BenchAnswer.Unknown, BenchAnswer.Unknown },
                new[]
                {
                    LotBench.AnswerOf(new PeakParResult.BudgetExceeded(nodes)),
                    LotBench.AnswerOf(new DeductionGrade.BudgetExceeded(nodes)),
                    LotBench.AnswerOf(new Uniqueness.BudgetExceeded(nodes)),
                    LotBench.AnswerOf(new NearMiss.Unknown(nodes)),
                    LotBench.AnswerOf(RewindReach.Unknown),
                    LotBench.AnswerOf(new FailCause.Unknown(nodes)),
                });
            Assert.Equal(
                new[] { BenchAnswer.Unsolvable, BenchAnswer.Graded, BenchAnswer.NeedsGuess, BenchAnswer.Contradiction, BenchAnswer.Winnable, BenchAnswer.NotWinnable, BenchAnswer.Capacity, BenchAnswer.Deduction },
                new[]
                {
                    LotBench.AnswerOf(new PeakParResult.Unsolvable()),
                    LotBench.AnswerOf(new DeductionGrade.Graded(DeductionRung.D2, new StepCount(3))),
                    LotBench.AnswerOf(new DeductionGrade.NeedsGuess()),
                    LotBench.AnswerOf(new Uniqueness.Contradiction()),
                    LotBench.AnswerOf(RewindReach.Winnable),
                    LotBench.AnswerOf(RewindReach.NotWinnable),
                    LotBench.AnswerOf(new FailCause.Capacity(new MoveCount(1))),
                    LotBench.AnswerOf(new FailCause.Deduction(new MoveCount(2))),
                });
        }

        [Fact]
        public void The_rewind_fallback_tries_the_rewind_one_move_short_of_the_limit()
        {
            BenchBuild build = LotBench.Build(12);
            Option<(BenchFail Fail, int Budget)> planted = Option.None<(BenchFail, int)>();
            foreach (BenchFail fail in LotBench.FailsOf(build.Levels))
            {
                if (!planted.HasValue)
                {
                    planted = OneShortCase(fail);
                }
            }

            Assert.True(planted.TryGet(out (BenchFail Fail, int Budget) found), "No fail position wins only from one move short of its rewind limit.");
            Assert.Equal(1, LotBench.RewindFallbackCases(new[] { found.Fail }, new NodeBudget(found.Budget)));
        }

        /// <summary>
        /// A budget that the rewind one move short of the limit wins within, while the longest allowed rewind needs more nodes
        /// and no shorter rewind wins within it: only that rewind can need the fallback.
        /// </summary>
        private static Option<(BenchFail Fail, int Budget)> OneShortCase(BenchFail fail)
        {
            LotLevel level = fail.Level.Built.Level;
            int limit = fail.Attempt.RewindLimit.Value;
            if (limit < 2
                || !fail.Attempt.PeekRewind(fail.Attempt.RewindLimit).TryGet(out LotState longest)
                || !fail.Attempt.PeekRewind(new MoveCount(limit - 1)).TryGet(out LotState oneShort))
            {
                return Option.None<(BenchFail, int)>();
            }

            Measured<SolveResult<Exit>> solved = LotSolver.SolveFromMeasured(level, oneShort, Ample);
            int budget = solved.Nodes.Value;
            if (!(solved.Result is SolveResult<Exit>.Solved) || budget < 1 || budget >= LotSolver.SolveFromMeasured(level, longest, Ample).Nodes.Value)
            {
                return Option.None<(BenchFail, int)>();
            }

            for (int moves = 1; moves < limit - 1; moves++)
            {
                if (fail.Attempt.PeekRewind(new MoveCount(moves)).TryGet(out LotState shorter)
                    && LotSolver.SolveFrom(level, shorter, new NodeBudget(budget)) is SolveResult<Exit>.Solved)
                {
                    return Option.None<(BenchFail, int)>();
                }
            }

            return Option.Some((fail, budget));
        }

        /// <summary>A budget that a shorter rewind of the fail wins within while the longest allowed rewind needs more nodes.</summary>
        private static Option<(BenchFail Fail, int Budget)> FallbackCase(BenchFail fail)
        {
            LotLevel level = fail.Level.Built.Level;
            int limit = fail.Attempt.RewindLimit.Value;
            if (limit < 2 || !fail.Attempt.PeekRewind(fail.Attempt.RewindLimit).TryGet(out LotState longest))
            {
                return Option.None<(BenchFail, int)>();
            }

            int longestNodes = LotSolver.SolveFromMeasured(level, longest, Ample).Nodes.Value;
            for (int moves = 1; moves < limit; moves++)
            {
                if (fail.Attempt.PeekRewind(new MoveCount(moves)).TryGet(out LotState shorter))
                {
                    Measured<SolveResult<Exit>> solved = LotSolver.SolveFromMeasured(level, shorter, Ample);
                    if (solved.Result is SolveResult<Exit>.Solved && solved.Nodes.Value >= 1 && solved.Nodes.Value < longestNodes)
                    {
                        return Option.Some((fail, solved.Nodes.Value));
                    }
                }
            }

            return Option.None<(BenchFail, int)>();
        }

        private static List<BenchSample> Measured(BenchBuild build)
        {
            ReadOnlyArray<BenchFail> fails = LotBench.FailsOf(build.Levels);
            return LotBench.PeakParSamples(build.Levels)
                .Concat(LotBench.GradeSamples(build.Levels))
                .Concat(LotBench.UniquenessSamples(build.Levels))
                .Concat(LotBench.NearMissSamples(fails))
                .Concat(LotBench.RewindReachSamples(fails))
                .Concat(LotBench.FailCauseSamples(fails))
                .ToList();
        }

        /// <summary>The solves the analysis asked for, their nodes in all and the largest, each solved again on its own.</summary>
        private static (int Solves, int Nodes, int Largest) Counts(LotLevel level, RecordingSolver solver)
        {
            List<int> nodes = solver.Asked.Select(state => LotSolver.SolveFromMeasured(level, state, Ample).Nodes.Value).ToList();
            return (nodes.Count, nodes.Sum(), nodes.Count == 0 ? 0 : nodes.Max());
        }

        private static int CountOf(uint mask)
        {
            int count = 0;
            for (uint rest = mask; rest != 0; rest &= rest - 1)
            {
                count++;
            }

            return count;
        }
    }
}
