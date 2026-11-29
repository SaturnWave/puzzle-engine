using System;
using System.Collections.Generic;
using System.Linq;
using PuzzleCore.Jam;
using PuzzleCore.Randomness;
using PuzzleCore.Rules;
using PuzzleCore.Search;
using PuzzleCore.Tests.Support;
using Xunit;

namespace PuzzleCore.Tests.Jam
{
    /// <summary>
    /// The measured searches the bench reads (P9): each gives the answer of the plain call, and its node count is exactly
    /// the smallest budget that still gets that answer, so the bench's p99 compares directly with a default budget.
    /// </summary>
    public sealed class MeasuredSolveTests
    {
        private static readonly NodeBudget Ample = new(20_000_000);

        [Fact]
        public void A_measured_solve_answers_as_the_plain_solve_with_the_smallest_budget_that_answers_it()
        {
            int solves = 0;
            foreach (LotLevel level in GeneratedLevels("solver-property-a", 40))
            {
                for (int bays = LotSolver.SetSize; bays <= level.Bays.Value; bays++)
                {
                    var capacity = new CapacityCount(bays);
                    Measured<SolveResult<Exit>> measured = LotSolver.SolveMeasured(level, capacity, Ample);

                    Assert.Equal(LotSolver.Solve(level, capacity, Ample), measured.Result);
                    AssertSmallestBudget(budget => LotSolver.Solve(level, capacity, budget), measured);
                    solves++;
                }
            }

            Assert.True(solves >= 100, "Only " + solves.ToString(System.Globalization.CultureInfo.InvariantCulture) + " solves were checked.");
        }

        [Fact]
        public void A_measured_solve_from_a_position_answers_as_the_plain_one_with_the_smallest_budget_that_answers_it()
        {
            int positions = 0;
            foreach (LotLevel level in GeneratedLevels("solver-property-b", 40))
            {
                var rules = new JamRules(level);
                ReadOnlyArray<Exit> path = Assert.IsType<SolveResult<Exit>.Solved>(LotSolver.Solve(level, level.Bays.AsCapacity, Ample)).Path;
                LotState state = rules.Start;
                for (int move = 0; move < path.Count; move += 3)
                {
                    Measured<SolveResult<Exit>> measured = LotSolver.SolveFromMeasured(level, state, Ample);
                    LotState position = state;

                    Assert.Equal(LotSolver.SolveFrom(level, position, Ample), measured.Result);
                    AssertSmallestBudget(budget => LotSolver.SolveFrom(level, position, budget), measured);
                    for (int step = move; step < Math.Min(move + 3, path.Count); step++)
                    {
                        state = Assert.IsType<MoveResult<LotState, ExitRejection>.Applied>(rules.TryApply(state, path[step])).Next;
                    }

                    positions++;
                }
            }

            Assert.True(positions >= 150, "Only " + positions.ToString(System.Globalization.CultureInfo.InvariantCulture) + " positions were checked.");
        }

        [Fact]
        public void A_measured_peak_par_answers_as_peak_par_with_the_nodes_of_each_bay_count_it_tried()
        {
            int levels = 0;
            foreach (LotLevel level in GeneratedLevels("solver-property-a", 40))
            {
                MeasuredPeakPar measured = LotSolver.PeakParMeasured(level, level.Bays.AsCapacity, Ample);
                var found = Assert.IsType<PeakParResult.Found>(measured.Result);
                IEnumerable<NodeCount> perBays = Enumerable.Range(LotSolver.SetSize, found.Peak.Value - LotSolver.SetSize + 1)
                    .Select(bays => LotSolver.SolveMeasured(level, new CapacityCount(bays), Ample).Nodes);

                Assert.Equal(LotSolver.PeakPar(level, level.Bays.AsCapacity, Ample), measured.Result);
                Assert.Equal(perBays, measured.Solves);
                levels++;
            }

            Assert.True(levels >= 30, "Too few levels were generated.");
        }

        [Fact]
        public void A_peak_par_that_runs_out_reports_every_solve_it_ran_up_to_the_one_that_ran_out()
        {
            LotLevel level = GeneratedLevels("solver-property-a", 40).First(candidate => candidate.VehicleCount >= 18);

            MeasuredPeakPar measured = LotSolver.PeakParMeasured(level, level.Bays.AsCapacity, new NodeBudget(2));

            var exceeded = Assert.IsType<PeakParResult.BudgetExceeded>(measured.Result);
            Assert.Equal(new NodeCount(3), exceeded.NodesUsed);
            Assert.Equal(new[] { new NodeCount(3) }, measured.Solves);
        }

        [Fact]
        public void A_position_with_full_bays_is_unsolvable_without_visiting_a_node()
        {
            // Parking 0, 2, 1 and 3 fills the four bays with B B R R (Boards.ThirdsBehindYellows).
            LotLevel level = Boards.Load(Boards.ThirdsBehindYellows());
            var rules = new JamRules(level);
            LotState state = rules.Start;
            foreach (int piece in new[] { 0, 2, 1, 3 })
            {
                state = Assert.IsType<MoveResult<LotState, ExitRejection>.Applied>(rules.TryApply(state, new Exit(new PieceId((byte)piece)))).Next;
            }

            Measured<SolveResult<Exit>> measured = LotSolver.SolveFromMeasured(level, state, Ample);

            Assert.Equal(0, state.FreeSlots);
            Assert.IsType<SolveResult<Exit>.Unsolvable>(measured.Result);
            Assert.Equal(new NodeCount(0), measured.Nodes);
        }

        [Fact]
        public void A_measured_grade_answers_as_the_plain_grade_with_the_smallest_budget_that_answers_it()
        {
            // campaign-jam's covered slots from 60 on are graded at D3, where the grader searches and counts nodes.
            PackId pack = PackId.Parse("campaign-jam").Or(default);
            int searched = 0;
            foreach (int slot in new[] { 64, 69, 74, 79 })
            {
                var built = Assert.IsType<BuildResult.Built>(LotPackBuilder.Build(pack, new LevelIndex(slot), Plans.Golden));
                var clues = new LotClues(built.Level.Level);
                Measured<DeductionGrade> measured = clues.GradeMeasured(Ample);

                Assert.Equal(clues.Grade(Ample), measured.Result);
                Assert.IsType<DeductionGrade.Graded>(measured.Result);
                if (measured.Nodes.Value > 0)
                {
                    Assert.Equal(measured.Result, clues.Grade(new NodeBudget(measured.Nodes.Value)));
                    if (measured.Nodes.Value > 1)
                    {
                        Assert.IsType<DeductionGrade.BudgetExceeded>(clues.Grade(new NodeBudget(measured.Nodes.Value - 1)));
                    }

                    searched++;
                }
            }

            Assert.True(searched > 0, "No D3 grade searched a node, so the budget check never ran.");
        }

        private static void AssertSmallestBudget(Func<NodeBudget, SolveResult<Exit>> solve, Measured<SolveResult<Exit>> measured)
        {
            Assert.False(measured.Result is SolveResult<Exit>.BudgetExceeded, "The ample budget ran out.");
            int nodes = measured.Nodes.Value;
            Assert.Equal(measured.Result, solve(new NodeBudget(Math.Max(nodes, 1))));
            if (nodes > 1)
            {
                Assert.IsType<SolveResult<Exit>.BudgetExceeded>(solve(new NodeBudget(nodes - 1)));
            }
        }

        private static IEnumerable<LotLevel> GeneratedLevels(string packText, int slots)
        {
            PackId pack = PackId.Parse(packText).Or(default);
            for (int index = 0; index < slots; index++)
            {
                var slot = new LevelIndex(index);
                if (LotGenerator.Generate(pack, slot, Plans.Golden.For(slot).Plain) is GenerateResult.Generated generated)
                {
                    yield return generated.Lot.Level;
                }
            }
        }
    }
}
