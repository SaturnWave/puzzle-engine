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
        public static PackFile ContainerOf(GradedLotPack pack) => ContainerOf(pack, LevelsOf(pack), PackVersion.First, ReadOnlyArray.Empty<PackLevel>());

        /// <summary>
        /// The next version of a released pack (Q120, Q155): the rebuilt pack's container under the same pack id, one version
        /// above the released one, whose <see cref="PackFile.Retired"/> keeps the boards the released version had retired and
        /// each board the update replaces or drops, so old records stay verifiable; and the map from the released version to
        /// it, slot by slot, which the update ships beside it. Each try is seeded from the pack id, the slot and the try, and
        /// the slots are built in order through the novelty gate (<see cref="LotPackSequence"/>, TC8), so a slot rebuilds the
        /// same board when its plan, the generator and the levels built before it have not changed: an update that only adds
        /// levels at the end replaces none, but a change at one slot can change the boards after it.
        /// Refused: a released pack of another game or of other rules, as no map carries progress across a change of them
        /// (Q166), a rebuilt pack under another id, and a rebuilt pack whose levels are the released ones (a version rises only
        /// when its levels change).
        /// </summary>
        public static PackUpdate NextVersionOf(PackFile released, GradedLotPack rebuilt)
        {
            if (released.Game != GameKind.Jam)
            {
                throw new ArgumentException("The pack writer writes Jam packs.", nameof(released));
            }

            if (released.RulesVersion != LotText.RulesVersion)
            {
                throw new ArgumentException("An update keeps the rules version: no map covers a change of the rules.", nameof(released));
            }

            if (rebuilt.Pack != released.Pack)
            {
                throw new ArgumentException("An update keeps the pack's id.", nameof(rebuilt));
            }

            ReadOnlyArray<PackLevel> levels = LevelsOf(rebuilt);
            if (levels.SequenceEqual(released.Levels))
            {
                throw new ArgumentException("An update changes at least one level.", nameof(rebuilt));
            }

            var version = new PackVersion(checked(released.PackVersion.Value + 1));
            PackFile next = ContainerOf(rebuilt, levels, version, RetiredAfter(released, levels));
            return new PackUpdate(next, PackMap.Between(released, next));
        }

        /// <summary>
        /// The retired boards of the version after <paramref name="released"/>: its retired boards and its levels, less every
        /// board the next version has; in ascending slot order, the older boards of a slot first.
        /// </summary>
        private static ReadOnlyArray<PackLevel> RetiredAfter(PackFile released, ReadOnlyArray<PackLevel> nextLevels)
        {
            // Only looked up, never enumerated.
            var live = new HashSet<PackLevel>(nextLevels);
            return ReadOnlyArray.CopyOf(released.Retired.Concat(released.Levels)
                .Where(level => !live.Contains(level))
                .OrderBy(level => level.Slot.Value));
        }

        private static ReadOnlyArray<PackLevel> LevelsOf(GradedLotPack pack) =>
            ReadOnlyArray.CopyOf(pack.Levels.Select(lot => new PackLevel(lot.Id, lot.Slot, lot.Fingerprint, LotText.Write(lot.Built.Level))));

        private static PackFile ContainerOf(GradedLotPack pack, ReadOnlyArray<PackLevel> levels, PackVersion version, ReadOnlyArray<PackLevel> retired) => new(
            GameKind.Jam,
            pack.Pack,
            version,
            LotText.RulesVersion,
            pack.GeneratorVersion,
            levels: levels,
            retired: retired);
    }

    /// <summary>The next version of a released pack and the map that carries each player's progress to it (Q120).</summary>
    public sealed record PackUpdate(PackFile Pack, PackMap Map);
}
