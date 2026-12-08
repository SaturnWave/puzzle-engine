using System;
using System.Linq;
using PuzzleClient;
using PuzzleCore;
using PuzzleCore.Search;
using PuzzleMeta;

namespace PuzzleEconomy
{
    /// <summary>The gold a total of days with the Daily Lot solved pays once (Q103): totals never reset, so each pays once.</summary>
    public sealed record StreakReward
    {
        public StreakReward(int daysSolved, Gold gold)
        {
            if (daysSolved < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(daysSolved), daysSolved, "A streak total counts at least one day.");
            }

            DaysSolved = daysSolved;
            Gold = gold;
        }

        public int DaysSolved { get; }

        public Gold Gold { get; }
    }

    /// <summary>
    /// The gold a player earns (the brief's starting economy, P14's design): per campaign win by its kind, per star of the
    /// win, per Daily Lot solved, and at the streak's totals, which come in ascending order with no total twice. Build it
    /// with named arguments: four of its figures are gold.
    /// </summary>
    public sealed record GoldRewards
    {
        public GoldRewards(Gold plainWin, Gold coveredWin, Gold perStar, Gold dailyLot, ReadOnlyArray<StreakReward> streak)
        {
            bool ascending = streak.Zip(streak.Skip(1), (earlier, later) => earlier.DaysSolved < later.DaysSolved).All(isAscending => isAscending);
            if (!ascending)
            {
                throw new ArgumentException("The streak's totals come in ascending order, none twice.", nameof(streak));
            }

            PlainWin = plainWin;
            CoveredWin = coveredWin;
            PerStar = perStar;
            DailyLot = dailyLot;
            Streak = streak;
        }

        public Gold PlainWin { get; }

        public Gold CoveredWin { get; }

        public Gold PerStar { get; }

        public Gold DailyLot { get; }

        public ReadOnlyArray<StreakReward> Streak { get; }

        /// <summary>A campaign win's base gold, before its stars.</summary>
        public Gold ForWin(LevelKind kind) => kind switch
        {
            LevelKind.Plan => PlainWin,
            LevelKind.Think => CoveredWin,
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown level kind."),
        };
    }

    /// <summary>What gold buys: the fail screen's spare ("+1 space") and rewind, and a skin. Build it with named arguments.</summary>
    public sealed record GoldPrices(Gold Spare, Gold Rewind, Gold Skin);

    /// <summary>
    /// Lives (Q102): <see cref="Max"/> lives and one back every <see cref="Refill"/>, from the moment level
    /// <see cref="StartWhenWon"/> is won (they start full); at most <see cref="LifeAdsPerDay"/> "+1 life" ads a UTC day
    /// (Q104), inside the shared caps. Build it with named arguments.
    /// </summary>
    public sealed record LivesRules
    {
        public LivesRules(int max, Duration refill, LevelNumber startWhenWon, int lifeAdsPerDay)
        {
            if (max < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(max), max, "A player holds at least one life.");
            }

            if (refill.Seconds < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(refill), refill.Seconds, "A life takes some time to come back.");
            }

            if (lifeAdsPerDay < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(lifeAdsPerDay), lifeAdsPerDay, "A count of ads is never negative.");
            }

            Max = max;
            Refill = refill;
            StartWhenWon = startWhenWon;
            LifeAdsPerDay = lifeAdsPerDay;
        }

        public int Max { get; }

        public Duration Refill { get; }

        public LevelNumber StartWhenWon { get; }

        public int LifeAdsPerDay { get; }
    }

    /// <summary>
    /// Insight charges (Q105): <see cref="WhenTaught"/> when Insight is taught (at the first fail on a covered level, or on
    /// reaching level <see cref="TaughtAtLevel"/>), one more for every <see cref="CoveredWinsPerCharge"/> covered levels won
    /// after that and <see cref="PerDailySolved"/> for each Daily Lot solved, and at most <see cref="Max"/> held: a charge
    /// earned at the cap is lost. The design also teaches Insight at a player's first stall (20 seconds idle) on a covered
    /// level; the simulator leaves that trigger out, as it plays no idle time inside an attempt, so its players may be
    /// taught a little later than the game's (the simulator's reading). Build it with named arguments.
    /// </summary>
    public sealed record InsightRules
    {
        public InsightRules(int whenTaught, int coveredWinsPerCharge, int perDailySolved, int max, LevelNumber taughtAtLevel)
        {
            if (max < 1 || whenTaught < 0 || whenTaught > max)
            {
                throw new ArgumentOutOfRangeException(nameof(whenTaught), whenTaught, "A player is taught Insight with 0 to max charges, and max is at least 1.");
            }

            if (coveredWinsPerCharge < 1 || perDailySolved < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(coveredWinsPerCharge), coveredWinsPerCharge, "A charge takes at least one covered win; a daily gives none or more.");
            }

            WhenTaught = whenTaught;
            CoveredWinsPerCharge = coveredWinsPerCharge;
            PerDailySolved = perDailySolved;
            Max = max;
            TaughtAtLevel = taughtAtLevel;
        }

        public int WhenTaught { get; }

        public int CoveredWinsPerCharge { get; }

        public int PerDailySolved { get; }

        public int Max { get; }

        public LevelNumber TaughtAtLevel { get; }
    }

    /// <summary>
    /// P10's onboarding rules as the economy meets them: the fail offer opens at level <see cref="FailOfferFrom"/>; on
    /// levels <see cref="FreeSparesFrom"/> to <see cref="FreeSparesTo"/> the first <see cref="FreeSpares"/> fails with a
    /// near miss offer the spare free; onboarding ends when level <see cref="EndsWhenWon"/> is won (the starter pack
    /// appears), though that level's own win still counts as onboarding for interstitials (<see cref="StageAtTheEndOf"/>);
    /// and the Daily Lot opens when level <see cref="DailyOpensWhenWon"/> is won (Q124, reading 3). Build it with named
    /// arguments.
    /// </summary>
    public sealed record OnboardingRules
    {
        public OnboardingRules(LevelNumber failOfferFrom, LevelNumber freeSparesFrom, LevelNumber freeSparesTo, int freeSpares, LevelNumber endsWhenWon, LevelNumber dailyOpensWhenWon)
        {
            if (freeSparesTo < freeSparesFrom || freeSpares < 0)
            {
                throw new ArgumentException("The free spares' levels run forwards, and their count is never negative.", nameof(freeSparesTo));
            }

            FailOfferFrom = failOfferFrom;
            FreeSparesFrom = freeSparesFrom;
            FreeSparesTo = freeSparesTo;
            FreeSpares = freeSpares;
            EndsWhenWon = endsWhenWon;
            DailyOpensWhenWon = dailyOpensWhenWon;
        }

        public LevelNumber FailOfferFrom { get; }

        public LevelNumber FreeSparesFrom { get; }

        public LevelNumber FreeSparesTo { get; }

        public int FreeSpares { get; }

        public LevelNumber EndsWhenWon { get; }

        public LevelNumber DailyOpensWhenWon { get; }

        /// <summary>Whether a fail on this level may get a free spare (while any are left).</summary>
        public bool OffersFreeSpareOn(LevelNumber level) => level >= FreeSparesFrom && level <= FreeSparesTo;

        /// <summary>
        /// The onboarding stage the interstitial rule is given at the end of a won level (Q124, reading 5): the win that
        /// ends onboarding still ends inside it, so the first interstitial can follow the next level's win at the earliest.
        /// </summary>
        public OnboardingStage StageAtTheEndOf(LevelNumber won) => won > EndsWhenWon ? OnboardingStage.Completed : OnboardingStage.InProgress;
    }

    /// <summary>The starter pack (Q107): once per player, its gold and its own skin, at its price.</summary>
    public sealed record StarterPack(Gold Gold, Money Price);

    /// <summary>
    /// What the shop sells (Q109): the gold packs (one currency, each product once: <see cref="RealMoney"/>'s storefront
    /// rules), the starter pack, Remove Ads, and how many skins gold can buy.
    /// </summary>
    public sealed record Products
    {
        public Products(ReadOnlyArray<GoldPack> goldPacks, StarterPack starter, Money removeAds, int skinsForGold)
        {
            if (goldPacks.Count == 0)
            {
                throw new ArgumentException("The shop sells at least one gold pack.", nameof(goldPacks));
            }

            CurrencyCode currency = goldPacks[0].Price.Currency;
            bool oneCurrency = goldPacks.All(pack => pack.Price.Currency == currency)
                && starter.Price.Currency == currency
                && removeAds.Currency == currency;
            if (!oneCurrency)
            {
                throw new ArgumentException("The shop prices every product in one currency.", nameof(goldPacks));
            }

            bool eachProductOnce = goldPacks.Select(pack => pack.Product.Value).Distinct(StringComparer.Ordinal).Count() == goldPacks.Count;
            if (!eachProductOnce)
            {
                throw new ArgumentException("The shop lists each gold pack's product once.", nameof(goldPacks));
            }

            if (skinsForGold < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(skinsForGold), skinsForGold, "A count of skins is never negative.");
            }

            GoldPacks = goldPacks;
            Starter = starter;
            RemoveAds = removeAds;
            SkinsForGold = skinsForGold;
        }

        public ReadOnlyArray<GoldPack> GoldPacks { get; }

        public StarterPack Starter { get; }

        public Money RemoveAds { get; }

        public int SkinsForGold { get; }

        public CurrencyCode Currency => GoldPacks[0].Price.Currency;
    }

    /// <summary>
    /// The economy's numbers under test: everything P14 item 3 re-derives. The shared caps are not here: the simulator
    /// plays them through the code that holds them (<see cref="PuzzleCore.Play.FailOffer"/>, <see cref="PuzzleCore.Play.RewardedAdCapState"/>,
    /// <see cref="Interstitials"/>), and K24's rewarded-ad day limit N is applied over <see cref="Interstitials.RewardedAdDayLimit"/>
    /// by <see cref="RewardedAdDayLimit"/>.
    /// </summary>
    public sealed record EconomySettings(
        GoldRewards Rewards,
        GoldPrices Prices,
        LivesRules Lives,
        InsightRules Insight,
        OnboardingRules Onboarding,
        RewardedAdDayLimit RewardedAdDayLimit,
        Products Products);
}
