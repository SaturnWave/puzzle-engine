using System;
using System.Linq;
using PuzzleCore.Jam;
using PuzzleCore.Randomness;
using PuzzleCore.Search;

namespace PuzzleCore.Gen
{
    /// <summary>One combination the bench plan takes: the slot's plain plan and, on a covered slot, the rung.</summary>
    public sealed record BenchShape(LotPlan Plan, Option<DeductionRung> Rung);

    /// <summary>
    /// The bench pack's content plan (P9, TC16): every level at the content caps the default budgets are set for, an 8×8
    /// lot with 24 vehicles, and every other level covered with 5 covers. Each cycle of <see cref="CycleSlots"/> slots
    /// starts with the core's 36 slots, where the bays (5 to 7), the covered levels' rung (D1 to D3) and the colours (5 or
    /// 6) take every combination, with the van share, pillars and interlock gate of the campaign's 8×8 boards. Since P10
    /// (its gate: a setting outside the bench plan is added to the bench pack first) the cycle goes on with the settings
    /// the campaign's plan takes outside the core, each at the caps, plain and covered at every rung: 4 bays, and the
    /// colours, van shares, pillars and interlock gates of its 5×5, 6×6 and 7×7 boards. The slack band runs from 0 to 3,
    /// the range the difficulty pass chooses from, as far as the bays leave room.
    /// </summary>
    public static class LotBenchPlan
    {
        public const int LotSide = 8;

        public const int Vehicles = 24;

        public const int Covers = 5;

        /// <summary>The core's slots at the start of each cycle (P9).</summary>
        public const int CoreSlots = 36;

        /// <summary>The slots each outside setting takes: plain, D1, plain, D2, plain, D3.</summary>
        private const int SlotsPerSetting = 6;

        /// <summary>The settings the campaign takes outside the core (P10), at the caps.</summary>
        private static readonly ReadOnlyArray<LotPlan> OutsideSettings = ReadOnlyArray.Of(
            AtTheCaps(bays: 4, colours: 5, maxSlack: 1, vanShare: new PerMille(250), pillars: 3, minBlocked: new PerMille(450)),
            AtTheCaps(bays: 5, colours: 3, maxSlack: 2, vanShare: new PerMille(0), pillars: 0, minBlocked: new PerMille(300)),
            AtTheCaps(bays: 5, colours: 3, maxSlack: 2, vanShare: new PerMille(150), pillars: 1, minBlocked: new PerMille(400)),
            AtTheCaps(bays: 5, colours: 4, maxSlack: 2, vanShare: new PerMille(200), pillars: 2, minBlocked: new PerMille(500)));

        public static PackId Pack { get; } =
            PackId.Parse("bench-jam").TryGet(out PackId pack) ? pack : throw new InvalidOperationException("The bench pack id is malformed.");

        /// <summary>The slots of one cycle: the core's, then the outside settings'.</summary>
        public static int CycleSlots { get; } = CoreSlots + (OutsideSettings.Count * SlotsPerSetting);

        /// <summary>Every shape the plan takes, from one cycle, in slot order.</summary>
        public static ReadOnlyArray<BenchShape> Shapes { get; } =
            ReadOnlyArray.CopyOf(Enumerable.Range(0, CycleSlots).Select(index => ShapeOf(new LevelIndex(index))).Distinct());

        public static LotPlan For(LevelIndex slot)
        {
            int index = slot.Value % CycleSlots;
            return index < CoreSlots
                ? AtTheCaps(bays: 5 + ((index / 2) % 3), colours: 5 + ((index / 18) % 2), maxSlack: 3, vanShare: new PerMille(250), pillars: 3, minBlocked: new PerMille(450))
                : OutsideSettings[(index - CoreSlots) / SlotsPerSetting];
        }

        /// <summary>Odd slots are covered.</summary>
        public static Option<CoverPlan> CoversFor(LevelIndex slot) =>
            slot.Value % 2 == 0 ? Option.None<CoverPlan>() : Option.Some(new CoverPlan(Covers, RungOf(slot)));

        /// <summary>The plain plan and, on a covered slot, the rung the plan gives the slot.</summary>
        public static BenchShape ShapeOf(LevelIndex slot)
        {
            Option<DeductionRung> rung = CoversFor(slot).TryGet(out CoverPlan? covers) ? Option.Some(covers.Rung) : Option.None<DeductionRung>();
            return new BenchShape(For(slot), rung);
        }

        private static LotPlan AtTheCaps(int bays, int colours, int maxSlack, PerMille vanShare, int pillars, PerMille minBlocked) => new(
            Width: LotSide,
            Height: LotSide,
            Colours: colours,
            Sets: Vehicles / LotSolver.SetSize,
            Bays: bays,
            MinSlack: 0,
            MaxSlack: maxSlack,
            VanShare: vanShare,
            Pillars: pillars,
            MinBlocked: minBlocked);

        /// <summary>The core's rung steps every six slots; an outside setting's is its covered slot's place among its three.</summary>
        private static DeductionRung RungOf(LevelIndex slot)
        {
            int index = slot.Value % CycleSlots;
            int step = index < CoreSlots ? (index / 6) % 3 : ((index - CoreSlots) % SlotsPerSetting) / 2;
            return step switch
            {
                0 => DeductionRung.D1,
                1 => DeductionRung.D2,
                _ => DeductionRung.D3,
            };
        }
    }
}
