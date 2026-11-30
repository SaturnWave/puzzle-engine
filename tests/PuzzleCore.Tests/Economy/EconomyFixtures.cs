using System;
using System.Linq;
using PuzzleClient;
using PuzzleCore.Randomness;
using PuzzleCore.Search;
using PuzzleEconomy;
using PuzzleMeta;
using SharedClient;

namespace PuzzleCore.Tests.Economy
{
    /// <summary>
    /// Hand-made inputs for the economy simulator's tests: odds tables of one bot whose chances are 0 or the whole where a
    /// test needs a certain outcome, the design's starting numbers, and profiles that copy the bot's greybox figures, so
    /// they play the campaign's odds exactly (<see cref="CampaignChances"/>).
    /// </summary>
    internal static class EconomyFixtures
    {
        public const string BotName = "Planner3";

        public static UtcDay FirstDay { get; } = new UtcDay(20454);

        public static Seed TestSeed { get; } = new Seed(7);

        /// <summary>A bot's 200 runs on a level: wins by stars, and of the fails the near misses and winnable rewinds.</summary>
        public static BotRuns Runs(int threeStars = 0, int twoStars = 0, int oneStar = 0, int nearMiss = 0, int rewind = 0) =>
            new BotRuns(BotName, runs: 200, wonThreeStars: threeStars, wonTwoStars: twoStars, wonOneStar: oneStar, nearMissYes: nearMiss, rewindWinnable: rewind);

        /// <summary>Every run won, at three stars.</summary>
        public static BotRuns AlwaysWins { get; } = Runs(threeStars: 200);

        /// <summary>An odds table of the given levels, numbered from 1, each with its kind and the bot's runs.</summary>
        public static OddsTable Table(int levels, Func<int, LevelKind> kind, Func<int, BotRuns> runs) =>
            new OddsTable(ReadOnlyArray.CopyOf(Enumerable.Range(1, levels).Select(number =>
                new OddsLevel(new LevelNumber(number), "level-" + number.ToString(System.Globalization.CultureInfo.InvariantCulture), kind(number), 1, ReadOnlyArray.Of(runs(number))))));

        /// <summary>A plain campaign of the given levels: the first <paramref name="easy"/> always won, the rest with <paramref name="later"/>.</summary>
        public static OddsTable Campaign(int levels, int easy, BotRuns later, LevelKind laterKind = LevelKind.Plan) =>
            Table(levels, number => number <= easy ? LevelKind.Plan : laterKind, number => number <= easy ? AlwaysWins : later);

        /// <summary>A greybox form with one plain and one covered level, whose couples start at level 1.</summary>
        public static OddsTable Greybox(BotRuns plain, BotRuns covered) =>
            Table(2, number => number == 1 ? LevelKind.Plan : LevelKind.Think, number => number == 1 ? plain : covered);

        /// <summary>The greybox both kinds of which the bot always wins.</summary>
        public static OddsTable WinningGreybox { get; } = Greybox(AlwaysWins, AlwaysWins);

        /// <summary>P14's starting numbers (docs/grilling/p14/design.md), as packs/jam/economy/economy.settings.json holds them.</summary>
        public static EconomySettings Settings { get; } = new EconomySettings(
            new GoldRewards(new Gold(10), new Gold(20), new Gold(5), new Gold(30), ReadOnlyArray.Of(
                new StreakReward(7, new Gold(100)), new StreakReward(30, new Gold(300)), new StreakReward(100, new Gold(1000)), new StreakReward(365, new Gold(3650)))),
            new GoldPrices(Spare: new Gold(150), Rewind: new Gold(50), Skin: new Gold(1000)),
            new LivesRules(5, Duration.FromMinutes(30), new LevelNumber(20), 3),
            new InsightRules(3, 3, 1, 3, new LevelNumber(27)),
            new OnboardingRules(new LevelNumber(12), new LevelNumber(5), new LevelNumber(11), 2, new LevelNumber(20), new LevelNumber(20)),
            RewardedAdDayLimit.Shipped,
            new Products(
                ReadOnlyArray.Of(Pack("gold-pack-1", 600, 199), Pack("gold-pack-2", 1700, 499), Pack("gold-pack-3", 3600, 999), Pack("gold-pack-4", 7800, 1999)),
                new StarterPack(new Gold(600), Usd(199)),
                Usd(499),
                8));

        public static Money Usd(long cents) => new Money(new CurrencyCode("USD"), cents);

        public static GoldPack Pack(string product, int gold, long cents) => new GoldPack(new ProductId(product), new Gold(gold), Usd(cents));

        /// <summary>Weights that always give <paramref name="count"/>.</summary>
        public static CountWeights Exactly(int count) =>
            new CountWeights(ReadOnlyArray.CopyOf(Enumerable.Range(1, count).Select(value => value == count ? PerMille.Whole : 0)));

        /// <summary>Every day played, in the given sessions of exactly the given attempts, never leaving after a fail, a minute an attempt.</summary>
        public static PlayHabits Habits(int sessions = 1, int attempts = 10, int quitAfterFail = 0) =>
            new PlayHabits(new PerMille(PerMille.Whole), Exactly(sessions), Exactly(attempts), new PerMille(quitAfterFail), new Duration(60), new Duration(60));

        /// <summary>Nothing taken on the fail screen.</summary>
        public static OfferTakeUp NoOffers { get; } = new OfferTakeUp(Ad: new PerMille(0), Spare: new PerMille(0), Rewind: new PerMille(0));

        /// <summary>No daily, no life ad, no peek, no skin.</summary>
        public static MetaHabits NoMeta { get; } = new MetaHabits(new PerMille(0), 1, new PerMille(0), new PerMille(0), new PerMille(0), new Gold(0));

        /// <summary>Rescues never win, retries win as the bot does, a peek changes nothing.</summary>
        public static Estimates Plain { get; } = new Estimates(WinAfterSpare: new PerMille(0), WinAfterRewind: new PerMille(0), RetryWinFloor: new PerMille(0), FailLeftByPeek: new PerMille(PerMille.Whole));

        /// <summary>As <see cref="Plain"/>, but every retry wins.</summary>
        public static Estimates RetriesWin { get; } = Plain with { RetryWinFloor = new PerMille(PerMille.Whole) };

        /// <summary>A profile on the bots' basis, copying the bot's figures on <paramref name="greybox"/>.</summary>
        public static PlayerProfile Profile(
            OddsTable greybox,
            string name = "regular",
            int share = PerMille.Whole,
            PlayHabits? play = null,
            OfferTakeUp? offers = null,
            MetaHabits? meta = null,
            Estimates? estimates = null,
            Spending? spending = null)
        {
            GreyboxSkill bot = GreyboxSkill.Of(new[] { greybox }, new LevelNumber(1), BotName);
            return new PlayerProfile(
                name,
                new PerMille(share),
                new Skill(SkillBasis.Bots, BotName, bot.Plain, bot.Covered),
                estimates ?? Plain,
                play ?? Habits(),
                offers ?? NoOffers,
                meta ?? NoMeta,
                spending ?? Spending.NeverBuys);
        }

        public static EconomyInputs Inputs(OddsTable campaign, OddsTable greybox, EconomySettings? settings = null, params PlayerProfile[] profiles) =>
            new EconomyInputs(settings ?? Settings, ReadOnlyArray.CopyOf(profiles), campaign, ReadOnlyArray.Of(greybox), new LevelNumber(1));

        /// <summary>One player of the first profile through the given days, on one worker.</summary>
        public static ProfileResult OnePlayer(EconomyInputs inputs, int days = 1) =>
            EconomySim.Run(inputs, new EconomyRun(1, days, TestSeed, FirstDay, 1)).Profiles[0];
    }
}
