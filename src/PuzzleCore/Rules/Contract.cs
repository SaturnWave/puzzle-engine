using System;
using System.Collections.Generic;

namespace PuzzleCore.Rules
{
    /// <summary>
    /// A puzzle state: a readonly struct packed into integers. Applying a move returns a new
    /// value, so a state is never shared or mutated.
    /// </summary>
    public interface IPuzzleState<TSelf> : IEquatable<TSelf>
        where TSelf : struct, IPuzzleState<TSelf>
    {
        ExactKey Exact { get; }

        CanonicalKey Canonical { get; }
    }

    /// <summary>Why a state can no longer be won without help. Closed set.</summary>
    public enum FailKind
    {
        /// <summary>No legal move is left. Cannot happen on a valid Jam level; evaluated defensively.</summary>
        NoLegalMove,

        /// <summary>Jam: every holding slot is full after set clears and the lot is not empty.</summary>
        SlotsFull,
    }

    /// <summary>The state of play. Closed set: InPlay, Won or Failed(kind).</summary>
    public abstract record Outcome
    {
        private Outcome()
        {
        }

        public sealed record InPlay : Outcome;

        public sealed record Won : Outcome;

        public sealed record Failed(FailKind Kind) : Outcome;
    }

    /// <summary>
    /// How far back a rewind may reach on the current line. A game rule, because it decides which
    /// recorded rewinds are valid. Closed set.
    /// </summary>
    public enum RewindFence
    {
        /// <summary>Back up to <c>Attempt.MaxRewind</c> moves, within the current line.</summary>
        None,

        /// <summary>
        /// As <see cref="None"/>, but never back past the last move that revealed a hidden cell, so a
        /// rewind sells planning and never a second look (Sealed Vials review, 2026-11-08).
        /// </summary>
        AtReveal,
    }

    /// <summary>When a game allows Insight. A game rule, like the rewind fence. Closed set.</summary>
    public enum InsightTiming
    {
        /// <summary>At any point of an attempt that has not ended, a fail screen included.</summary>
        AnyTime,

        /// <summary>Only while the attempt is in play (Covered Lot, Q27).</summary>
        InPlayOnly,
    }

    /// <summary>The result of trying one move: Applied(next, events) or Illegal(reason). Illegal moves cost nothing.</summary>
    public abstract record MoveResult<TState, TRejection>
        where TState : struct
        where TRejection : class
    {
        private MoveResult()
        {
        }

        public sealed record Applied(TState Next, ReadOnlyArray<PuzzleEvent> Events) : MoveResult<TState, TRejection>;

        public sealed record Illegal(TRejection Reason) : MoveResult<TState, TRejection>;
    }

    /// <summary>
    /// The rules of one game. The client never decides the rules: the game, generator, bots
    /// and server validator all call this.
    /// </summary>
    public interface IPuzzleRules<TState, TMove, TRejection>
        where TState : struct, IPuzzleState<TState>
        where TMove : struct, IEquatable<TMove>
        where TRejection : class
    {
        /// <summary>Appends every legal move in a stable order (ascending ids).</summary>
        void AppendLegalMoves(in TState state, List<TMove> into);

        MoveResult<TState, TRejection> TryApply(in TState state, TMove move);

        Outcome Evaluate(in TState state);

        /// <summary>The state with one more spare (Sort: an empty vial; Jam: a slot), or None at the packing limit.</summary>
        Option<TState> TryWithOneSpare(in TState state);

        /// <summary>The capacity now in play (Sort: vials; Jam: holding slots), spare included. Added to the brief's sketch for SpareAdded.</summary>
        CapacityCount CapacityOf(in TState state);

        /// <summary>
        /// How far back a rewind may reach. Added to the brief's sketch: the Sealed Vials review of
        /// 2026-11-08 makes the rewind limit an input from each game.
        /// </summary>
        RewindFence RewindFence { get; }
    }

    /// <summary>
    /// What a game with hidden cells lets an Insight show (Q27). Optional, next to
    /// <see cref="IPuzzleRules{TState, TMove, TRejection}"/>, so that rules without it keep compiling. An attempt whose
    /// rules implement it refuses an Insight with InsightUnavailable, and does not spend it, unless the cell is hidden in
    /// the current state and not yet seen and, under <see cref="InsightTiming.InPlayOnly"/>, the attempt is in play.
    /// Without it, the attempt only limits Insight to once.
    /// </summary>
    public interface IInsightRules<TState>
        where TState : struct
    {
        InsightTiming InsightTiming { get; }

        /// <summary>
        /// Whether the cell started hidden and no move has revealed it in <paramref name="state"/>. An Insight changes
        /// only the attempt's SeenSet, which the attempt checks itself.
        /// </summary>
        bool IsHidden(in TState state, HiddenCell cell);
    }
}
