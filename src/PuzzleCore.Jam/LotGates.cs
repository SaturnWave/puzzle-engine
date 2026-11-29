using System;
using PuzzleCore.Randomness;

namespace PuzzleCore.Jam
{
    /// <summary>The bots a slot's gates may ask (Q40): Expert wins every built level, so no gate asks it. Add new members at the end only.</summary>
    public enum GatedBot
    {
        Greedy,
        Planner1,
        Planner3,
    }

    /// <summary>
    /// Plays a bot on a built level for the bot gates (P10). Covered Lot's bots live in PuzzleCore.Bot, which this assembly
    /// cannot reference, so the builder is handed them: PuzzleCore.Gen's <c>LotGateBots</c> plays them as sim does.
    /// </summary>
    public interface ILotGateBots
    {
        /// <summary>The bot's Won per mille over its runs on the level built for that slot of the pack.</summary>
        PerMille WonPerMille(GatedBot bot, PackId pack, LevelIndex slot, BuiltLevel level);
    }

    /// <summary>For a builder handed no bots: a slot with bot gates cannot be built, and says so.</summary>
    public sealed class NoGateBots : ILotGateBots
    {
        public static NoGateBots Instance { get; } = new NoGateBots();

        private NoGateBots()
        {
        }

        public PerMille WonPerMille(GatedBot bot, PackId pack, LevelIndex slot, BuiltLevel level) =>
            throw new InvalidOperationException(
                "Slot " + slot.ToString() + " of " + pack.Value + " has bot gates, and this builder has no bots: build it through PuzzleCore.Gen.");
    }

    /// <summary>
    /// A slot's bot gates (P10; CoveredLot.md, generator step 7): limits on the bots' Won per mille over their runs on a
    /// built level. A level outside a limit is thrown away like a failed try, and the builder tries again. The greedy cap
    /// keeps out levels the greedy habit wins too often (they ask for no planning); Planner1's floor keeps a slip-prone
    /// novice able to win; Planner3's band, the reference bot's, sets how hard the slot is. Absent limits do not apply, and
    /// <see cref="None"/> has none. Build it with named arguments: its limits share one type.
    /// </summary>
    public sealed record LotGates
    {
        public LotGates(Option<PerMille> greedyAtMost, Option<PerMille> planner1AtLeast, Option<PerMille> planner3AtLeast, Option<PerMille> planner3AtMost)
        {
            bool isEmptyBand = planner3AtLeast.TryGet(out PerMille low) && planner3AtMost.TryGet(out PerMille high) && low.Value > high.Value;
            if (isEmptyBand)
            {
                throw new ArgumentException("Planner3's band ends below where it starts.", nameof(planner3AtMost));
            }

            GreedyAtMost = greedyAtMost;
            Planner1AtLeast = planner1AtLeast;
            Planner3AtLeast = planner3AtLeast;
            Planner3AtMost = planner3AtMost;
        }

        public static LotGates None { get; } = new LotGates(
            greedyAtMost: Option.None<PerMille>(),
            planner1AtLeast: Option.None<PerMille>(),
            planner3AtLeast: Option.None<PerMille>(),
            planner3AtMost: Option.None<PerMille>());

        /// <summary>The greedy cap: Greedy may win at most this often.</summary>
        public Option<PerMille> GreedyAtMost { get; }

        /// <summary>The novice floor: Planner1 must win at least this often.</summary>
        public Option<PerMille> Planner1AtLeast { get; }

        /// <summary>The bottom of the reference band: Planner3 must win at least this often.</summary>
        public Option<PerMille> Planner3AtLeast { get; }

        /// <summary>The top of the reference band: Planner3 may win at most this often.</summary>
        public Option<PerMille> Planner3AtMost { get; }

        public bool IsNone => !GreedyAtMost.HasValue && !Planner1AtLeast.HasValue && !Planner3AtLeast.HasValue && !Planner3AtMost.HasValue;

        /// <summary>
        /// The first limit the level breaks, or None when it keeps them all. The cheapest bot goes first (Greedy, then
        /// Planner1, then Planner3), and a bot plays only when a limit asks for it and no earlier limit is broken, so a slot
        /// without gates plays none.
        /// </summary>
        public Option<TryFailure> FirstFailure(ILotGateBots bots, PackId pack, LevelIndex slot, BuiltLevel level)
        {
            if (GreedyAtMost.TryGet(out PerMille cap) && bots.WonPerMille(GatedBot.Greedy, pack, slot, level).Value > cap.Value)
            {
                return Option.Some(TryFailure.GreedyAboveCap);
            }

            if (Planner1AtLeast.TryGet(out PerMille floor) && bots.WonPerMille(GatedBot.Planner1, pack, slot, level).Value < floor.Value)
            {
                return Option.Some(TryFailure.Planner1BelowFloor);
            }

            if (!Planner3AtLeast.HasValue && !Planner3AtMost.HasValue)
            {
                return Option.None<TryFailure>();
            }

            int won = bots.WonPerMille(GatedBot.Planner3, pack, slot, level).Value;
            if (Planner3AtLeast.TryGet(out PerMille low) && won < low.Value)
            {
                return Option.Some(TryFailure.Planner3BelowBand);
            }

            return Planner3AtMost.TryGet(out PerMille high) && won > high.Value
                ? Option.Some(TryFailure.Planner3AboveBand)
                : Option.None<TryFailure>();
        }
    }
}
