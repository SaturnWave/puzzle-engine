using System;
using PuzzleCore.Jam;
using PuzzleCore.Randomness;
using PuzzleCore.Records;
using PuzzleCore.Search;

namespace PuzzleCore.Gen
{
    /// <summary>
    /// A built and graded campaign level: its id, slot and fingerprint, the built level, its grades and the Jam-only
    /// CSV features. One row of the grading report and one level of the presentation file.
    /// </summary>
    public sealed record GradedLot(
        LevelId Id,
        LevelIndex Slot,
        LevelFingerprint Fingerprint,
        BuiltLevel Built,
        LevelGrade Grade,
        Thousandths Branching,
        Thousandths BuriedThird);

    /// <summary>Graded(level) or Rejected(the pack builder's reason). Closed set.</summary>
    public abstract record LotGradeResult
    {
        private LotGradeResult()
        {
        }

        public sealed record Graded(GradedLot Lot) : LotGradeResult;

        public sealed record Rejected(BuildFailure Reason) : LotGradeResult;
    }

    /// <summary>
    /// Grades campaign slots: a pack's slots as <see cref="LotPackSequence"/> built them, as the pack writer does, or a
    /// slot built alone.
    /// </summary>
    public static class LotGrading
    {
        /// <summary>
        /// Builds the slot of the plan alone (<see cref="LotPackBuilder"/>, its bot gates played by <see cref="LotGateBots"/>),
        /// for tools and tests, and grades it; a pack's slot is graded from its sequence. DeadEnd runs 1,000 playouts, so a
        /// level takes about a tenth of a second. The pack id must leave room for the slot's level id (<see cref="LevelId.For"/>).
        /// </summary>
        public static LotGradeResult Grade(PackId pack, LotContentPlan plan, LevelIndex slot)
        {
            LevelId id = RequiredId(pack, slot);
            return Grade(id, pack, slot, LotPackBuilder.Build(pack, slot, plan, NoveltyWindow.Empty, LotGateBots.Instance));
        }

        /// <summary>Grades a slot as the pack built it (<see cref="LotPackSequence"/>); its id is required as above.</summary>
        public static LotGradeResult Grade(PackId pack, PackSlot slot) => Grade(RequiredId(pack, slot.Slot), pack, slot.Slot, slot.Result);

        /// <summary>
        /// Whether slots 0 to slotCount - 1 of the pack all have level ids (<see cref="LevelId.For"/>). Ids grow with
        /// the slot's digits, so the last slot's id is the longest.
        /// </summary>
        public static bool HasRoomForIds(PackId pack, int slotCount)
        {
            if (slotCount < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(slotCount), slotCount, "A slot count is never negative.");
            }

            return slotCount == 0 || LevelId.For(pack, new LevelIndex(slotCount - 1)).HasValue;
        }

        /// <summary>The fingerprint of the level's canonical text, in the form records and presentation files carry.</summary>
        internal static LevelFingerprint FingerprintOf(LotLevel level) => LevelFingerprint.OfText(LotText.Write(level));

        private static LevelId RequiredId(PackId pack, LevelIndex slot) => LevelId.For(pack, slot).TryGet(out LevelId id)
            ? id
            : throw new ArgumentException("The pack id leaves no room for the level id of slot " + slot.ToString() + ".", nameof(pack));

        private static LotGradeResult Grade(LevelId id, PackId pack, LevelIndex slot, BuildResult build) => build switch
        {
            BuildResult.Built built => new LotGradeResult.Graded(new GradedLot(
                Id: id,
                Slot: slot,
                Fingerprint: FingerprintOf(built.Level.Level),
                Built: built.Level,
                Grade: LotGrades.Of(built.Level, pack, slot),
                Branching: LotFeatures.Branching(built.Level),
                BuriedThird: LotFeatures.BuriedThird(built.Level.Level))),
            BuildResult.Rejected rejected => new LotGradeResult.Rejected(rejected.Reason),
            _ => throw new NotSupportedException("BuildResult is a closed set."),
        };
    }
}
