using System;
using PuzzleCore.Randomness;

namespace PuzzleCore.Jam
{
    /// <summary>A slot of a pack as the sequence built it.</summary>
    public sealed record PackSlot(LevelIndex Slot, BuildResult Result);

    /// <summary>
    /// A pack's slots built in order from slot 0, each novel against the last levels built before it (TC8). This is what a
    /// pack holds: the pack writer, gen, sim and the playtest build their slots here. A rejected slot leaves the window as
    /// it was.
    /// </summary>
    public sealed class LotPackSequence
    {
        private readonly PackId _pack;
        private int _nextSlot;

        public LotPackSequence(PackId pack)
            : this(pack, NoveltyWindow.Empty)
        {
        }

        /// <summary>
        /// The pack's slots after the levels in <paramref name="before"/>, which slot 0 must already differ from. A pack is
        /// built after nothing (<see cref="LotPackSequence(PackId)"/>).
        /// </summary>
        public LotPackSequence(PackId pack, NoveltyWindow before)
        {
            _pack = pack;
            Recent = before;
        }

        /// <summary>The shapes the next slot must differ from: those of the last levels built, at most <see cref="NoveltyWindow.Size"/>.</summary>
        public NoveltyWindow Recent { get; private set; }

        public PackSlot BuildNext()
        {
            var slot = new LevelIndex(_nextSlot);
            BuildResult result = LotPackBuilder.Build(_pack, slot, Recent);
            if (result is BuildResult.Built built)
            {
                Recent = Recent.With(LotShape.Of(built.Level.Level));
            }

            _nextSlot++;
            return new PackSlot(slot, result);
        }

        /// <summary>Slots 0 to <paramref name="count"/> - 1 of the pack.</summary>
        public static ReadOnlyArray<PackSlot> First(PackId pack, int count) => First(pack, count, NoveltyWindow.Empty);

        /// <summary>Slots 0 to <paramref name="count"/> - 1 after the levels in <paramref name="before"/>, which a pack has none of.</summary>
        public static ReadOnlyArray<PackSlot> First(PackId pack, int count, NoveltyWindow before)
        {
            if (count < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(count), count, "A slot count is never negative.");
            }

            var sequence = new LotPackSequence(pack, before);
            var slots = new PackSlot[count];
            for (int index = 0; index < count; index++)
            {
                slots[index] = sequence.BuildNext();
            }

            return ReadOnlyArray.Of(slots);
        }
    }
}
