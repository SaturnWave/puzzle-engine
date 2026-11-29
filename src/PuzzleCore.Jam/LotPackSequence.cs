using System;
using PuzzleCore.Randomness;

namespace PuzzleCore.Jam
{
    /// <summary>A slot of a pack as the sequence built it.</summary>
    public sealed record PackSlot(LevelIndex Slot, BuildResult Result);

    /// <summary>
    /// A pack's slots built in order from slot 0 from a content plan, each novel against the last levels built before it
    /// (TC8) and judged by its slot's bot gates (P10). This is what a pack holds: the pack writer, gen and sim build their
    /// slots here, and the playtest loads the pack the writer wrote. A rejected slot leaves the window as it was.
    /// </summary>
    public sealed class LotPackSequence
    {
        private readonly PackId _pack;
        private readonly LotContentPlan _plan;
        private readonly ILotGateBots _bots;
        private int _nextSlot;

        /// <summary>The pack's slots with no bot to play the gates: for a plan without them.</summary>
        public LotPackSequence(PackId pack, LotContentPlan plan)
            : this(pack, plan, NoveltyWindow.Empty, NoGateBots.Instance)
        {
        }

        /// <summary>The pack's slots after the levels in <paramref name="before"/>, for a plan without bot gates.</summary>
        public LotPackSequence(PackId pack, LotContentPlan plan, NoveltyWindow before)
            : this(pack, plan, before, NoGateBots.Instance)
        {
        }

        /// <summary>
        /// The pack's slots after the levels in <paramref name="before"/>, which slot 0 must already differ from, with the
        /// bot gates played by <paramref name="bots"/>. A pack is built after nothing.
        /// </summary>
        public LotPackSequence(PackId pack, LotContentPlan plan, NoveltyWindow before, ILotGateBots bots)
        {
            _pack = pack;
            _plan = plan;
            _bots = bots;
            Recent = before;
        }

        /// <summary>The shapes the next slot must differ from: those of the last levels built, at most <see cref="NoveltyWindow.Size"/>.</summary>
        public NoveltyWindow Recent { get; private set; }

        /// <summary>The next slot. Past the plan's end there is none: ArgumentOutOfRangeException.</summary>
        public PackSlot BuildNext()
        {
            var slot = new LevelIndex(_nextSlot);
            BuildResult result = LotPackBuilder.Build(_pack, slot, _plan, Recent, _bots);
            if (result is BuildResult.Built built)
            {
                Recent = Recent.With(LotShape.Of(built.Level.Level));
            }

            _nextSlot++;
            return new PackSlot(slot, result);
        }

        /// <summary>Slots 0 to <paramref name="count"/> - 1 of the pack, for a plan without bot gates.</summary>
        public static ReadOnlyArray<PackSlot> First(PackId pack, LotContentPlan plan, int count) =>
            First(pack, plan, count, NoveltyWindow.Empty, NoGateBots.Instance);

        /// <summary>Slots 0 to <paramref name="count"/> - 1 after the levels in <paramref name="before"/>, for a plan without bot gates.</summary>
        public static ReadOnlyArray<PackSlot> First(PackId pack, LotContentPlan plan, int count, NoveltyWindow before) =>
            First(pack, plan, count, before, NoGateBots.Instance);

        /// <summary>
        /// Slots 0 to <paramref name="count"/> - 1 after the levels in <paramref name="before"/>, which a pack has none of,
        /// with the bot gates played by <paramref name="bots"/>. The count is never negative and never past the plan's end.
        /// </summary>
        public static ReadOnlyArray<PackSlot> First(PackId pack, LotContentPlan plan, int count, NoveltyWindow before, ILotGateBots bots)
        {
            bool isPastTheEnd = plan.Length.TryGet(out int length) && count > length;
            if (count < 0 || isPastTheEnd)
            {
                throw new ArgumentOutOfRangeException(nameof(count), count, "A slot count is never negative, nor more than the plan's slots.");
            }

            var sequence = new LotPackSequence(pack, plan, before, bots);
            var slots = new PackSlot[count];
            for (int index = 0; index < count; index++)
            {
                slots[index] = sequence.BuildNext();
            }

            return ReadOnlyArray.Of(slots);
        }
    }
}
