using System;
using System.Collections.Generic;
using System.Linq;
using PuzzleCore.Jam;
using PuzzleCore.Packs;
using PuzzleCore.Randomness;
using PuzzleCore.Records;

namespace PuzzleCore.Gen
{
    /// <summary>A slot the pack leaves out, with the builder's reason: one line of its build report.</summary>
    public sealed record RejectedSlot(LevelIndex Slot, BuildResult.Rejected Rejection);

    /// <summary>
    /// The graded levels of one pack, in strictly ascending slot order, each with its slot's level id and the
    /// fingerprint of its canonical text: what the level files, the presentation file, the grading report and the pack
    /// itself are written from. Rejected slots are not among the levels; they are in <see cref="Rejected"/>, in strictly
    /// ascending slot order. Gen writes each level's text beside the presentation file that names its fingerprint, so a
    /// level whose fingerprint is not its text's is refused, and so is a level the text cannot write
    /// (<see cref="LotText"/> has letters for colours 1-6 only). The pack's <see cref="PresentationFile"/> is built at
    /// once, and it refuses levels that break its rules. Every refusal is an ArgumentException that names the argument at
    /// fault: pack, levels or rejected.
    /// </summary>
    public sealed class GradedLotPack
    {
        public GradedLotPack(PackId pack, GeneratorVersion generatorVersion, IEnumerable<GradedLot> levels)
            : this(pack, generatorVersion, levels, Enumerable.Empty<RejectedSlot>())
        {
        }

        public GradedLotPack(PackId pack, GeneratorVersion generatorVersion, IEnumerable<GradedLot> levels, IEnumerable<RejectedSlot> rejected)
        {
            GeneratorVersion = generatorVersion;
            Levels = ReadOnlyArray.CopyOf(levels);
            foreach (GradedLot level in Levels)
            {
                if (level.Fingerprint != TextFingerprintOf(level, nameof(levels)))
                {
                    throw new ArgumentException("A level's fingerprint is the fingerprint of its canonical text.", nameof(levels));
                }
            }

            Presentation = new PresentationFile(GameKind.Jam, pack, ReadOnlyArray.CopyOf(Levels.Select(level =>
                new PresentationLevel(level.Id, level.Slot, level.Fingerprint, level.Grade))));
            Rejected = ReadOnlyArray.CopyOf(rejected);
            CheckRejected(nameof(rejected));
        }

        public PackId Pack => Presentation.Pack;

        /// <summary>The version of the plan and generator that built the levels (Q29), which the pack's header carries.</summary>
        public GeneratorVersion GeneratorVersion { get; }

        public ReadOnlyArray<GradedLot> Levels { get; }

        public ReadOnlyArray<RejectedSlot> Rejected { get; }

        public PresentationFile Presentation { get; }

        /// <summary>Rejected slots are in strictly ascending order, apart from the levels' slots, and have level ids.</summary>
        private void CheckRejected(string rejectedParameter)
        {
            var levelSlots = new HashSet<int>(Levels.Select(level => level.Slot.Value));
            for (int index = 0; index < Rejected.Count; index++)
            {
                LevelIndex slot = Rejected[index].Slot;
                bool isOutOfOrder = index > 0 && slot.Value <= Rejected[index - 1].Slot.Value;
                if (isOutOfOrder || levelSlots.Contains(slot.Value) || !LevelId.For(Pack, slot).HasValue)
                {
                    throw new ArgumentException("A rejected slot is listed once, in slot order, and is no level's slot.", rejectedParameter);
                }
            }
        }

        /// <summary>The fingerprint of the level's canonical text. A level the text cannot write is refused, with the text's reason inside.</summary>
        private static LevelFingerprint TextFingerprintOf(GradedLot level, string levelsParameter)
        {
            try
            {
                return LotGrading.FingerprintOf(level.Built.Level);
            }
            catch (ArgumentOutOfRangeException unwritable)
            {
                throw new ArgumentException("Level " + level.Id.Value + " has no pc-lot text.", levelsParameter, unwritable);
            }
        }
    }
}
