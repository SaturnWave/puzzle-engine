using System;
using PuzzleCore.Jam;
using PuzzleCore.Play;
using PuzzleCore.Rules;
using PuzzleCore.Search;

namespace PuzzleCore.Validation
{
    /// <summary>How a replayed attempt stands at the end of its record. Closed set.</summary>
    public enum AttemptEnd
    {
        Won,
        Failed,
        Conceded,

        /// <summary>Still in play: the player retried or left the level; a record does not say which.</summary>
        InPlay,
    }

    /// <summary>Whether a position can still be won as it stands, with no further spare or rewind. Closed set.</summary>
    public enum Winnability
    {
        Winnable,
        NotWinnable,

        /// <summary>The solve ran out of its budget.</summary>
        Unknown,
    }

    /// <summary>
    /// The final position of a replayed attempt, for offline reports such as the validate command (TC13). It solves, which
    /// the validator never does.
    /// </summary>
    public static class LotFinalPosition
    {
        /// <summary>How the attempt ended; a concede counts as conceded even after a fail.</summary>
        public static AttemptEnd EndOf(Attempt<LotState, Exit, ExitRejection> attempt)
        {
            if (attempt.Conceded)
            {
                return AttemptEnd.Conceded;
            }

            return attempt.Outcome switch
            {
                Outcome.Won => AttemptEnd.Won,
                Outcome.Failed => AttemptEnd.Failed,
                Outcome.InPlay => AttemptEnd.InPlay,
                _ => throw new InvalidOperationException("Unknown outcome."),
            };
        }

        /// <summary>Whether the position can still be won with the bays it has, a taken spare included.</summary>
        public static Winnability WinnabilityOf(LotLevel level, LotState position, NodeBudget budget) =>
            LotSolver.SolveFrom(level, position, budget) switch
            {
                SolveResult<Exit>.Solved => Winnability.Winnable,
                SolveResult<Exit>.Unsolvable => Winnability.NotWinnable,
                SolveResult<Exit>.BudgetExceeded => Winnability.Unknown,
                _ => throw new InvalidOperationException("Unknown solve result."),
            };
    }
}
