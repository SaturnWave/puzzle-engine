#nullable enable
using System;
using PuzzleCore;
using PuzzleMeta;

namespace SharedClient.Analytics
{
    /// <summary>A gold option's price as the fail screen shows it: the gold, and its real-money label beside it (K24).</summary>
    public sealed class GoldPrice
    {
        public GoldPrice(Gold gold, RealMoneyLabel label)
        {
            Gold = gold;
            Label = label;
        }

        public Gold Gold { get; }

        public RealMoneyLabel Label { get; }
    }

    /// <summary>
    /// What the player did with one option of a fail screen (the schema's offer_result): declined it, took it, or took a
    /// rewind of a length they chose. Closed set.
    /// </summary>
    public abstract class OfferChoice
    {
        /// <summary>The engine's longest rewind (shared §2): Attempt's MaxRewind, which the engine's tests compare with this.</summary>
        public const int LongestRewind = 5;

        private OfferChoice()
        {
        }

        /// <summary>The player chose something else on the screen.</summary>
        public sealed class Declined : OfferChoice
        {
        }

        /// <summary>The player took a spare, for gold or for an ad.</summary>
        public sealed class Accepted : OfferChoice
        {
        }

        /// <summary>The player took a rewind, for gold or for an ad, of this many moves: 1 to <see cref="LongestRewind"/>.</summary>
        public sealed class RewindAccepted : OfferChoice
        {
            public RewindAccepted(MoveCount moves)
            {
                if (moves.Value < 1 || moves.Value > LongestRewind)
                {
                    throw new ArgumentOutOfRangeException(nameof(moves), moves.Value, "A rewind goes back 1 to 5 moves.");
                }

                Moves = moves;
            }

            public MoveCount Moves { get; }
        }
    }
}
