using System;
using PuzzleCore.Jam;
using PuzzleCore.Randomness;
using PuzzleCore.Search;

namespace PuzzleCore.Gen
{
    /// <summary>
    /// The bench pack's content plan (P9, TC16): every level at the content caps the default budgets are set for, an 8×8
    /// lot with 24 vehicles, and every other level covered with 5 covers. Over each 36 slots the bays (5 to 7), the
    /// covered levels' rung (D1 to D3) and the colours (5 or 6) take every combination. The slack band, 0 to 3, is the
    /// range the difficulty pass chooses from (P10); the vans, pillars and interlock are the campaign's 8×8 row's.
    /// </summary>
    public static class LotBenchPlan
    {
        public const int LotSide = 8;

        public const int Vehicles = 24;

        public const int Covers = 5;

        public static PackId Pack { get; } =
            PackId.Parse("bench-jam").TryGet(out PackId pack) ? pack : throw new InvalidOperationException("The bench pack id is malformed.");

        public static LotPlan For(LevelIndex slot) => new(
            Width: LotSide,
            Height: LotSide,
            Colours: 5 + ((slot.Value / 18) % 2),
            Sets: Vehicles / LotSolver.SetSize,
            Bays: 5 + ((slot.Value / 2) % 3),
            MinSlack: 0,
            MaxSlack: 3,
            VanShare: new PerMille(250),
            Pillars: 3,
            MinBlocked: new PerMille(450));

        /// <summary>Odd slots are covered.</summary>
        public static Option<CoverPlan> CoversFor(LevelIndex slot) =>
            slot.Value % 2 == 0 ? Option.None<CoverPlan>() : Option.Some(new CoverPlan(Covers, RungOf(slot)));

        private static DeductionRung RungOf(LevelIndex slot) => ((slot.Value / 6) % 3) switch
        {
            0 => DeductionRung.D1,
            1 => DeductionRung.D2,
            _ => DeductionRung.D3,
        };
    }
}
