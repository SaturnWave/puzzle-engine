using System;
using PuzzleCore.Bot;
using PuzzleCore.Bot.Jam;
using PuzzleCore.Jam;
using PuzzleCore.Randomness;

namespace PuzzleCore.Gen
{
    /// <summary>
    /// The bot gates' bots (P10): Covered Lot's Greedy, Planner1 and Planner3, each playing its 200 runs on a built level as
    /// sim plays them (<see cref="LotSim.WonPerMille"/>, on the same Bot streams), spread over every processor. So sim's
    /// figures for a gated level are the ones its gates passed. Every pack Gen builds plays its gates with these.
    /// </summary>
    public sealed class LotGateBots : ILotGateBots
    {
        private LotGateBots()
        {
        }

        public static LotGateBots Instance { get; } = new LotGateBots();

        public PerMille WonPerMille(GatedBot bot, PackId pack, LevelIndex slot, BuiltLevel level) =>
            LotSim.WonPerMille(pack, slot, level, ProfileOf(bot), WorkerCount.EveryProcessor);

        /// <summary>The bot profile a gate asks for.</summary>
        public static BotProfile ProfileOf(GatedBot bot) => bot switch
        {
            GatedBot.Greedy => LotBots.Greedy,
            GatedBot.Planner1 => LotBots.Planner1,
            GatedBot.Planner3 => LotBots.Planner3,
            _ => throw new ArgumentOutOfRangeException(nameof(bot), bot, "Unknown gated bot."),
        };
    }
}
