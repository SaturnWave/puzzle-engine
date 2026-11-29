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
    /// The pack writer (P7, Q29, TC14): a pack's slots built in order from a content plan with the novelty gate and the
    /// plan's bot gates (<see cref="LotPackSequence"/>, <see cref="LotGateBots"/>), each built level graded, and the pack's
    /// container. A slot the builder rejects is left out of the pack and kept for its build report.
    /// </summary>
    public static class LotPackWriter
    {
        /// <summary>
        /// Slots 0 to <paramref name="slotCount"/> - 1 of the pack, built from the plan and graded. <paramref name="onSlot"/>
        /// hears each slot in order as it is graded. Refuses a negative count, a count past the plan's end and a pack id
        /// that leaves no room for the level ids.
        /// </summary>
        public static GradedLotPack Build(PackId pack, LotContentPlan plan, int slotCount, Action<PackSlot, LotGradeResult>? onSlot = null) =>
            Build(pack, plan, slotCount, NoveltyWindow.Empty, onSlot);

        /// <summary>
        /// As <see cref="Build(PackId, LotContentPlan, int, Action{PackSlot, LotGradeResult})"/>, with slot 0 already novel
        /// against the levels in <paramref name="before"/>; a pack has none.
        /// </summary>
        public static GradedLotPack Build(PackId pack, LotContentPlan plan, int slotCount, NoveltyWindow before, Action<PackSlot, LotGradeResult>? onSlot = null)
        {
            if (!LotGrading.HasRoomForIds(pack, slotCount))
            {
                throw new ArgumentException("The pack id leaves no room for the level ids of its slots.", nameof(pack));
            }

            if (plan.Length.TryGet(out int length) && slotCount > length)
            {
                throw new ArgumentOutOfRangeException(nameof(slotCount), slotCount, "The plan ends before the last slot.");
            }

            var sequence = new LotPackSequence(pack, plan, before, LotGateBots.Instance);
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

            return new GradedLotPack(pack, plan.GeneratorVersion, levels, rejected);
        }

        /// <summary>
        /// The pack's container: its header, with the rules version of its texts and the generator version of the plan that
        /// built it, and each level's id, slot, fingerprint and canonical text. A pack as first built: pack version 1,
        /// nothing retired.
        /// </summary>
        public static PackFile ContainerOf(GradedLotPack pack) => new(
            GameKind.Jam,
            pack.Pack,
            PackVersion.First,
            LotText.RulesVersion,
            pack.GeneratorVersion,
            levels: ReadOnlyArray.CopyOf(pack.Levels.Select(lot => new PackLevel(lot.Id, lot.Slot, lot.Fingerprint, LotText.Write(lot.Built.Level)))),
            retired: ReadOnlyArray.Empty<PackLevel>());
    }
}
