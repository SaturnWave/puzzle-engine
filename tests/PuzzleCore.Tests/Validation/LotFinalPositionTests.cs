using System.Collections.Generic;
using PuzzleCore.Jam;
using PuzzleCore.Play;
using PuzzleCore.Randomness;
using PuzzleCore.Records;
using PuzzleCore.Rules;
using PuzzleCore.Search;
using PuzzleCore.Tests.Support;
using PuzzleCore.Validation;
using Xunit;
using static PuzzleCore.Tests.Validation.ValidationRecords;

namespace PuzzleCore.Tests.Validation
{
    /// <summary>How a replayed attempt ended, and whether its final position could still be won (P6).</summary>
    public sealed class LotFinalPositionTests
    {
        private static readonly NodeBudget Generous = new(20_000_000);

        [Theory]
        [InlineData(new[] { 0, 3, 4, 2, 8, 5, 1, 6, 7 }, false, AttemptEnd.Won)] // the brief's winning line
        [InlineData(new[] { 0, 3, 1, 8 }, false, AttemptEnd.Failed)]
        [InlineData(new[] { 0 }, false, AttemptEnd.InPlay)]
        [InlineData(new[] { 0 }, true, AttemptEnd.Conceded)]
        [InlineData(new[] { 0, 3, 1, 8 }, true, AttemptEnd.Conceded)] // conceded on the fail screen
        public void The_end_says_how_the_attempt_stands(int[] pieces, bool concedes, AttemptEnd expected)
        {
            var rules = new JamRules(SixBySixBoard());
            var attempt = new Attempt<LotState, Exit, ExitRejection>(rules, rules.Start, PlayMode.Campaign);
            foreach (int piece in pieces)
            {
                Assert.IsType<StepResult<ExitRejection>.Done>(attempt.Move(new Exit(new PieceId((byte)piece))));
            }

            if (concedes)
            {
                Assert.IsType<StepResult<ExitRejection>.Done>(attempt.Concede());
            }

            Assert.Equal(expected, LotFinalPosition.EndOf(attempt));
        }

        [Fact]
        public void Winnability_agrees_with_a_search_of_every_line()
        {
            var verdicts = new HashSet<Winnability>();
            var levels = new List<LotLevel> { SixBySixBoard() };
            for (int slot = 0; slot < 5; slot++)
            {
                levels.Add(Assert.IsType<BuildResult.Built>(LotPackBuilder.Build(CampaignJam, new LevelIndex(slot), Plans.Golden)).Level.Level);
            }

            for (int index = 0; index < levels.Count; index++)
            {
                var rules = new JamRules(levels[index]);
                var everyLine = new EveryLine(rules);
                for (int run = 0; run < 20; run++)
                {
                    Pcg32 random = Pcg32.Seeded((ulong)((index * 20) + run), 13UL);
                    LotState state = rules.Start;
                    while (true)
                    {
                        AssertAgrees(levels[index], everyLine, state, verdicts);
                        var moves = new List<Exit>();
                        rules.AppendLegalMoves(state, moves);
                        if (moves.Count == 0)
                        {
                            break;
                        }

                        Exit move = moves[random.NextIndex(moves.Count)];
                        state = Assert.IsType<MoveResult<LotState, ExitRejection>.Applied>(rules.TryApply(state, move)).Next;
                    }

                    if (rules.Evaluate(state) is Outcome.Failed && rules.TryWithOneSpare(state).TryGet(out LotState spared))
                    {
                        AssertAgrees(levels[index], everyLine, spared, verdicts);
                    }
                }
            }

            Assert.Contains(Winnability.Winnable, verdicts);
            Assert.Contains(Winnability.NotWinnable, verdicts);
        }

        [Fact]
        public void A_solve_that_runs_out_of_its_budget_is_unknown()
        {
            LotLevel level = SixBySixBoard();

            Assert.Equal(Winnability.Unknown, LotFinalPosition.WinnabilityOf(level, LotState.Start(level), new NodeBudget(1)));
        }

        private static void AssertAgrees(LotLevel level, EveryLine everyLine, LotState state, HashSet<Winnability> verdicts)
        {
            Winnability verdict = LotFinalPosition.WinnabilityOf(level, state, Generous);

            Assert.Equal(everyLine.CanStillWin(state) ? Winnability.Winnable : Winnability.NotWinnable, verdict);
            verdicts.Add(verdict);
        }
    }
}
