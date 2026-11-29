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
            for (int index = 0; index < 72; index++)
            {
                var slot = new LevelIndex(index);
                LotPlan plan = LotBenchPlan.For(slot);
                Option<CoverPlan> covers = LotBenchPlan.CoversFor(slot);

                Assert.Equal((8, 8, 8, 0, 3), (plan.Width, plan.Height, plan.Sets, plan.MinSlack, plan.MaxSlack));
                Assert.InRange(plan.Bays, 5, 7);
                Assert.InRange(plan.Colours, 5, 6);
                Assert.Equal(index % 2 == 1, covers.HasValue);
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

                Assert.Equal((level.Id, BenchCheck.PeakPar, "Found", false), (sample.Level, sample.Check, sample.Answer, sample.RanOut));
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
            Assert.All(grades, grade => Assert.Equal("Graded", grade.Answer));
            for (int index = 0; index < covered.Count; index++)
            {
                var clues = new LotClues(covered[index].Built.Level);
                int nodes = samples[index].Nodes.Value;

                Assert.Equal(("Unique", 1), (samples[index].Answer, samples[index].Solves));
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

                Assert.Equal(SimNames.Of(FailAnalysis.NearMissOf(fail.Attempt, solver, Ample)), nearMisses[index].Answer);
                Assert.Equal(FailAnalysis.RewindReachOf(fail.Attempt, solver, Ample).ToString(), reaches[index].Answer);
                Assert.Equal(SimNames.Of(cause), causes[index].Answer);
                Assert.All(new[] { nearMisses[index], reaches[index], causes[index] }, sample =>
                {
                    Assert.Equal(fail.Level.Id, sample.Level);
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
