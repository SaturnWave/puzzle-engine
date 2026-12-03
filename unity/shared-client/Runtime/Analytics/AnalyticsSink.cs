#nullable enable
using System;

namespace SharedClient.Analytics
{
    /// <summary>What became of a write or a deletion at a destination. Closed set.</summary>
    public enum SinkResult
    {
        /// <summary>The destination confirmed it.</summary>
        Done,

        /// <summary>The destination answered and refused it.</summary>
        Refused,

        /// <summary>No answer: the phone is offline, the call timed out, or the destination could not be reached.</summary>
        Unreachable,
    }

    /// <summary>
    /// Where the outbox's batches go (Q91): a destination the game picks, such as Cloud Save or an HTTPS server, which the
    /// package does not know. Each call reports its result exactly once, through its callback, on the thread the game keeps
    /// its outbox on.
    /// </summary>
    public interface IAnalyticsSink
    {
        /// <summary>Stores the write's body under its key, replacing what an earlier write of the same batch stored.</summary>
        void Write(PendingWrite write, Action<SinkResult> reported);

        /// <summary>
        /// Deletes everything the destination holds for this player, on withdrawal (Q91): every key it wrote, then the
        /// player's account there, where it has one.
        /// </summary>
        void DeleteEverything(Action<SinkResult> reported);
    }
}
