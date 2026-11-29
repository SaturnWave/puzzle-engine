using System;
using System.Collections.Generic;
using System.Linq;
using PuzzleCore.Jam;
using PuzzleCore.Play;
using PuzzleCore.Randomness;
using PuzzleCore.Records;
using PuzzleCore.Rules;
using PuzzleCore.Search;
using PuzzleCore.Validation;
using Xunit;
using static PuzzleCore.Tests.Validation.ValidationRecords;

namespace PuzzleCore.Tests.Validation
{
    /// <summary>
    /// The solver and the validator agree (P6's gate; shared-design.md §4). Every solved path validates as a win; an illegal
    /// move injected anywhere in it is Invalid at that index; and from positions mid-game the solver's path is accepted,
    /// while a position it calls unsolvable has no winning line.
    /// </summary>
    public sealed class SolverValidatorAgreementTests
    {
        private static readonly NodeBudget Generous = new(20_000_000);

        /// <summary>campaign-jam's first forty slots, and covered slots at D2 and D3 after them.</summary>
        private static readonly Lazy<IReadOnlyList<SlotLevel>> Levels = new(() =>
            Enumerable.Range(0, 40).Concat(new[] { 44, 49, 54, 59, 64, 69, 74, 79, 84, 89, 94, 99 })
                .Select(slot => new SlotLevel(slot, Assert.IsType<BuildResult.Built>(LotPackBuilder.Build(CampaignJam, new LevelIndex(slot))).Level))
                .ToList());

        [Fact]
        public void Every_solved_level_validates_as_won()
        {
            var validator = new LotReplayValidator(new LotSlotLevels());
            foreach (SlotLevel slot in Levels.Value)
            {
                LotLevel level = slot.Built.Level;
                foreach (ReadOnlyArray<Exit> path in new[] { Solved(level, LotState.Start(level)), slot.Built.ParPath })
                {
                    ReplayVerdict verdict = validator.Validate(Record(slot, path.Select(Moved)));

                    Assert.Equal(new ReplayVerdict.Valid(new Outcome.Won(), new MoveCount(path.Count), SpareUsed: false), verdict);
                }
            }
        }

        [Fact]
        public void An_illegal_move_injected_anywhere_is_invalid_at_its_index()
        {
            var validator = new LotReplayValidator(Registered());
            int blocked = 0;
            int gone = 0;
            foreach (SlotLevel slot in Levels.Value)
            {
                var rules = new JamRules(slot.Built.Level);
                ReadOnlyArray<Exit> path = Solved(slot.Built.Level, rules.Start);
                LotState state = rules.Start;
                for (int index = 0; index < path.Count; index++)
                {
                    foreach (Exit illegal in IllegalExits(rules, state, ref blocked, ref gone))
                    {
                        IEnumerable<Exit> line = path.Take(index).Append(illegal).Concat(path.Skip(index));

                        ReplayVerdict verdict = validator.Validate(Record(slot, line.Select(Moved)));

                        Assert.Equal(new ReplayVerdict.Invalid(new ActionIndex(index), InvalidReason.IllegalMove), verdict);
                    }

                    state = Apply(rules, state, path[index]);
                }
            }

            Assert.True(blocked > 0 && gone > 0, "Both a blocked vehicle and one that has left must have been injected.");
        }

        [Fact]
        public void The_solvers_verdict_on_a_position_mid_game_agrees_with_the_validator()
        {
            var validator = new LotReplayValidator(Registered());
            int solvedMidGame = 0;
            int unsolvableChecked = 0;
            int spareRescues = 0;
            foreach (SlotLevel slot in Levels.Value)
            {
                var rules = new JamRules(slot.Built.Level);
                ReadOnlyArray<Exit> winning = Solved(slot.Built.Level, rules.Start);
                for (int run = 0; run < 8; run++)
                {
                    // Part of a winning line, then up to five random moves off it.
                    Pcg32 random = Pcg32.Seeded((ulong)((slot.Slot * 8) + run), 11UL);
                    var attempt = new Attempt<LotState, Exit, ExitRejection>(rules, rules.Start, PlayMode.Campaign);
                    List<Exit> played = winning.Take(random.NextIndex(winning.Count)).ToList();
                    played.ForEach(move => attempt.Move(move));
                    for (int detour = random.NextIndex(6); detour > 0 && attempt.Outcome is Outcome.InPlay; detour--)
                    {
                        var moves = new List<Exit>();
                        rules.AppendLegalMoves(attempt.Current, moves);
                        Exit move = moves[random.NextIndex(moves.Count)];
                        attempt.Move(move);
                        played.Add(move);
                    }

                    IEnumerable<RecordAction<Exit>> prefix = played.Select(Moved);
                    if (attempt.Outcome is Outcome.Failed)
                    {
                        if (attempt.PeekSpare().TryGet(out LotState spared)
                            && LotSolver.SolveFrom(slot.Built.Level, spared, Generous) is SolveResult<Exit>.Solved rescue)
                        {
                            ReplayVerdict won = validator.Validate(Record(slot, prefix.Append(TakeSpare()).Concat(rescue.Path.Select(Moved))));

                            Assert.Equal(new ReplayVerdict.Valid(new Outcome.Won(), new MoveCount(played.Count + rescue.Path.Count), SpareUsed: true), won);
                            spareRescues++;
                        }

                        continue;
                    }

                    switch (LotSolver.SolveFrom(slot.Built.Level, attempt.Current, Generous))
                    {
                        case SolveResult<Exit>.Solved solved:
                            ReplayVerdict verdict = validator.Validate(Record(slot, prefix.Concat(solved.Path.Select(Moved))));

                            Assert.Equal(new ReplayVerdict.Valid(new Outcome.Won(), new MoveCount(played.Count + solved.Path.Count), SpareUsed: false), verdict);
                            solvedMidGame++;
                            break;
                        case SolveResult<Exit>.Unsolvable when slot.Built.Level.VehicleCount - played.Count <= 8:
                            Assert.False(HasAWinningLine(rules, attempt.Current), "The solver missed a winning line.");
                            unsolvableChecked++;
                            break;
                    }
                }
            }

            // Every case must have been met, or the test proves nothing about it.
            Assert.NotEqual(0, solvedMidGame);
            Assert.NotEqual(0, unsolvableChecked);
            Assert.NotEqual(0, spareRescues);
        }

        /// <summary>The built levels as hand-made ones, so that each record does not build its slot again.</summary>
        private static HandMadeLotLevels Registered() => new(Levels.Value
            .Select(slot => new HandMadeLotLevel(CampaignJam, LevelId.For(CampaignJam, new LevelIndex(slot.Slot)).Or(default), slot.Built.Level))
            .ToArray());

        private static string Record(SlotLevel slot, IEnumerable<RecordAction<Exit>> actions) => Write(
            CampaignJam, LevelId.For(CampaignJam, new LevelIndex(slot.Slot)).Or(default).Value, slot.Built.Level, PlayMode.Campaign, actions.ToArray());

        private static RecordAction<Exit> Moved(Exit exit) => Move(exit.Piece.Value);

        private static ReadOnlyArray<Exit> Solved(LotLevel level, LotState state) =>
            Assert.IsType<SolveResult<Exit>.Solved>(LotSolver.SolveFrom(level, state, Generous)).Path;

        private static LotState Apply(JamRules rules, LotState state, Exit move) =>
            Assert.IsType<MoveResult<LotState, ExitRejection>.Applied>(rules.TryApply(state, move)).Next;

        /// <summary>From this position, one blocked vehicle and one that has left, as far as each exists.</summary>
        private static IReadOnlyList<Exit> IllegalExits(JamRules rules, LotState state, ref int blocked, ref int gone)
        {
            var illegal = new List<Exit>();
            List<PieceId> pieces = rules.Level.Vehicles.Select(vehicle => vehicle.Id).ToList();
            foreach (PieceId piece in pieces.Where(piece => !state.HasExited(piece)))
            {
                if (rules.TryApply(state, new Exit(piece)) is MoveResult<LotState, ExitRejection>.Illegal)
                {
                    illegal.Add(new Exit(piece));
                    blocked++;
                    break;
                }
            }

            foreach (PieceId piece in pieces.Where(piece => state.HasExited(piece)).Take(1))
            {
                illegal.Add(new Exit(piece));
                gone++;
            }

            return illegal;
        }

        /// <summary>Every line of legal moves from the position, searched to its end.</summary>
        private static bool HasAWinningLine(JamRules rules, LotState state)
        {
            if (rules.Evaluate(state) is Outcome.Won)
            {
                return true;
            }

            var moves = new List<Exit>();
            rules.AppendLegalMoves(state, moves);
            return moves.Any(move => HasAWinningLine(rules, Apply(rules, state, move)));
        }

        private sealed record SlotLevel(int Slot, BuiltLevel Built);
    }
}
