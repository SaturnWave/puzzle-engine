using System.Collections.Generic;
using System.Linq;
using PuzzleCore.Jam;
using PuzzleCore.Rules;
using Xunit;

namespace PuzzleCore.Tests.Validation
{
    /// <summary>
    /// A search of every line of legal moves, independent of the solver: whether a position can still be won. It remembers
    /// the positions it found lost.
    /// </summary>
    internal sealed class EveryLine
    {
        private readonly JamRules _rules;
        private readonly HashSet<LotState> _lost = new();

        public EveryLine(JamRules rules) => _rules = rules;

        public bool CanStillWin(LotState state)
        {
            if (_rules.Evaluate(state) is Outcome.Won)
            {
                return true;
            }

            if (_lost.Contains(state))
            {
                return false;
            }

            var moves = new List<Exit>();
            _rules.AppendLegalMoves(state, moves);
            if (moves.Any(move => CanStillWin(Assert.IsType<MoveResult<LotState, ExitRejection>.Applied>(_rules.TryApply(state, move)).Next)))
            {
                return true;
            }

            _lost.Add(state);
            return false;
        }
    }
}
