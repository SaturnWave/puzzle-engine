using System;
using System.Collections.Generic;
using System.Linq;
using PuzzleCore.Jam;
using PuzzleCore.Packs;
using PuzzleCore.Randomness;
using PuzzleCore.Records;

namespace PuzzleCore.Gen
{
    /// <summary>
    /// The pack writer (P7, Q29, TC14): a pack's slots built in order with the novelty gate
    /// (<see cref="LotPackSequence"/>), each built level graded, and the pack's container. A slot the builder rejects is
    /// left out of the pack and kept for its build report.
    /// </summary>
    public static class LotPackWriter
    {
        /// <summary>
        /// Slots 0 to <paramref name="slotCount"/> - 1 of the pack, built and graded. <paramref name="onSlot"/> hears each
        /// slot in order as it is graded. Refuses a negative count and a pack id that leaves no room for the level ids.
        /// </summary>
        public static GradedLotPack Build(PackId pack, int slotCount, Action<PackSlot, LotGradeResult>? onSlot = null) =>
            Build(pack, slotCount, NoveltyWindow.Empty, onSlot);

        /// <summary>
        /// As <see cref="Build(PackId, int, Action{PackSlot, LotGradeResult})"/>, with slot 0 already novel against the
        /// levels in <paramref name="before"/> (<see cref="LotPackSequence(PackId, NoveltyWindow)"/>); a pack has none.
        /// </summary>
        public static GradedLotPack Build(PackId pack, int slotCount, NoveltyWindow before, Action<PackSlot, LotGradeResult>? onSlot = null)
        {
            if (!LotGrading.HasRoomForIds(pack, slotCount))
            {
                throw new ArgumentException("The pack id leaves no room for the level ids of its slots.", nameof(pack));
            }

            var sequence = new LotPackSequence(pack, before);
            var levels = new List<GradedLot>();
            var rejected = new List<RejectedSlot>();
            for (int index = 0; index < slotCount; index++)
            {
                PackSlot slot = sequence.BuildNext();
                LotGradeResult result = LotGrading.Grade(pack, slot);
                if (result is LotGradeResult.Graded graded)
                {
                    levels.Add(graded.Lot);
                }

                if (slot.Result is BuildResult.Rejected rejection)
                {
                    rejected.Add(new RejectedSlot(slot.Slot, rejection));
                }

                onSlot?.Invoke(slot, result);
            }

            return new GradedLotPack(pack, levels, rejected);
        }

        /// <summary>
        /// The pack's container: its header, with the rules version of its texts and the builder's generator version, and
        /// each level's id, slot, fingerprint and canonical text. A pack as first built: pack version 1, nothing retired.
        /// </summary>
        public static PackFile ContainerOf(GradedLotPack pack) => new(
            GameKind.Jam,
            pack.Pack,
            PackVersion.First,
            LotText.RulesVersion,
            LotPackBuilder.GeneratorVersion,
            levels: ReadOnlyArray.CopyOf(pack.Levels.Select(lot => new PackLevel(lot.Id, lot.Slot, lot.Fingerprint, LotText.Write(lot.Built.Level)))),
            retired: ReadOnlyArray.Empty<PackLevel>());
    }
}
