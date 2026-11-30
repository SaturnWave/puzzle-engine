using System;
using System.Collections.Generic;
using PuzzleClient;

namespace PuzzleEconomy
{
    /// <summary>
    /// What the economy simulator counts for each player. Closed set; the report names each by <see cref="Metrics.NameOf"/>,
    /// never by its ToString or ordinal. Gold is in gold, spend in the currency's minor units, everything else a count.
    /// </summary>
    public enum Metric
    {
        /// <summary>Days the player opened the game.</summary>
        ActiveDays,

        /// <summary>Active days with at least one campaign attempt.</summary>
        CampaignDays,

        /// <summary>Campaign attempts started.</summary>
        Attempts,

        /// <summary>Campaign levels won.</summary>
        LevelsWon,

        /// <summary>Campaign attempts that ended failed, after any rescue.</summary>
        FailedAttempts,

        GoldFromPlainWins,
        GoldFromCoveredWins,
        GoldFromStars,
        GoldFromDaily,
        GoldFromStreak,
        GoldFromStarterPack,
        GoldFromPacks,
        GoldOnSpares,
        GoldOnRewinds,
        GoldOnSkins,

        /// <summary>Fail screens shown (each counts toward the 4 a game session).</summary>
        FailScreens,

        /// <summary>Fails past the fail offer's first level that showed the free retry alone, because the game session had shown its 4 screens.</summary>
        FailScreensWithheldByCap,

        SpareOffers,
        SparesBought,

        /// <summary>Screens where the player would have bought the spare but held too little gold.</summary>
        SparesWantedUnaffordable,

        RewindOffers,
        RewindsBought,
        RewindsWantedUnaffordable,

        /// <summary>Fail screens with the rewarded ad on them.</summary>
        AdOffers,

        /// <summary>Rewarded ads watched on the fail screen.</summary>
        FailScreenAds,

        /// <summary>Screens that sold the spare or the rewind but showed no ad, by the first cap that held it back.</summary>
        AdsWithheldFirstGame,
        AdsWithheldPerAttempt,
        AdsWithheldPerSession,
        AdsWithheldPerDay,

        /// <summary>Onboarding's free spares taken.</summary>
        FreeSpares,

        /// <summary>Attempts won after a spare or a rewind.</summary>
        RescuedWins,

        /// <summary>Attempts whose every rescue failed: the simulator plays at most three fail screens and rescues an attempt, and the attempt ends when the third rescue fails too.</summary>
        RescuesCutShort,

        LivesSpent,

        /// <summary>Times the player had no life left when about to start a level not yet won.</summary>
        Blocks,

        /// <summary>Active days with at least one block.</summary>
        BlockedDays,

        /// <summary>Planned campaign attempts a block took from the day.</summary>
        AttemptsLostToBlocks,

        LifeAds,

        /// <summary>Out-of-lives cards with no "+1 life" ad, because the day's life ads were used up.</summary>
        LifeAdsWithheldLifeAdLimit,

        /// <summary>Out-of-lives cards with no "+1 life" ad, because the shared rewarded-ad caps were reached.</summary>
        LifeAdsWithheldSharedCaps,

        InsightTaught,

        /// <summary>Insight charges received, the teaching's included.</summary>
        InsightCharges,

        /// <summary>Charges earned while the player held the most allowed, and so lost.</summary>
        InsightChargesLost,

        Peeks,

        /// <summary>Covered retries where the player wanted a peek and held no charge.</summary>
        PeeksWantedWithoutCharge,

        CoveredLevelsWon,
        CoveredLevelsWonAfterPeek,

        DailyPlayed,
        DailySolved,
        DailySolvedFirstTry,
        StreakRewards,

        /// <summary>Every rewarded ad watched: the fail screen's and the life ads.</summary>
        RewardedAds,

        /// <summary>Active days with at least 1, 2, 3, 4 and 5 rewarded ads watched.</summary>
        DaysWithRewardedAds1,
        DaysWithRewardedAds2,
        DaysWithRewardedAds3,
        DaysWithRewardedAds4,
        DaysWithRewardedAds5,

        Interstitials,

        /// <summary>Won campaign levels that showed no interstitial, by the rule that held it back (<see cref="InterstitialSkipReason"/>).</summary>
        SkippedAdsRemoved,
        SkippedAdsRemovedBySpend,
        SkippedOnboarding,
        SkippedFirstThreeDays,
        SkippedRecentPurchase,
        SkippedRecentRewardedAd,
        SkippedRewardedAdDayLimit,
        SkippedInterstitialDayLimit,
        SkippedTooSoon,
        SkippedTooFewWins,

        /// <summary>Active days on which the rewarded-ad day limit held back at least one interstitial.</summary>
        DaysCutByRewardedAdLimit,

        StarterPacks,
        GoldPacks,
        RemoveAdsBought,

        /// <summary>Real money spent, in the currency's minor units.</summary>
        Spend,

        /// <summary>Players whose spend reached the price of Remove Ads (K24's Remove Ads by spend).</summary>
        AdsRemovedBySpend,

        Skins,

        /// <summary>Gold held at the end.</summary>
        EndGold,

        /// <summary>The level the player had reached at the end (the next level to win).</summary>
        EndLevel,
    }

    /// <summary>The fixed names of the metrics, and the metric that counts each interstitial skip.</summary>
    public static class Metrics
    {
        /// <summary>Every metric, in the report's order.</summary>
        public static IReadOnlyList<Metric> All { get; } = Enum.GetValues<Metric>();

        public static string NameOf(Metric metric) => metric switch
        {
            Metric.ActiveDays => "active_days",
            Metric.CampaignDays => "campaign_days",
            Metric.Attempts => "attempts",
            Metric.LevelsWon => "levels_won",
            Metric.FailedAttempts => "failed_attempts",
            Metric.GoldFromPlainWins => "gold_from_plain_wins",
            Metric.GoldFromCoveredWins => "gold_from_covered_wins",
            Metric.GoldFromStars => "gold_from_stars",
            Metric.GoldFromDaily => "gold_from_daily",
            Metric.GoldFromStreak => "gold_from_streak",
            Metric.GoldFromStarterPack => "gold_from_starter_pack",
            Metric.GoldFromPacks => "gold_from_packs",
            Metric.GoldOnSpares => "gold_on_spares",
            Metric.GoldOnRewinds => "gold_on_rewinds",
            Metric.GoldOnSkins => "gold_on_skins",
            Metric.FailScreens => "fail_screens",
            Metric.FailScreensWithheldByCap => "fail_screens_withheld_by_cap",
            Metric.SpareOffers => "spare_offers",
            Metric.SparesBought => "spares_bought",
            Metric.SparesWantedUnaffordable => "spares_wanted_unaffordable",
            Metric.RewindOffers => "rewind_offers",
            Metric.RewindsBought => "rewinds_bought",
            Metric.RewindsWantedUnaffordable => "rewinds_wanted_unaffordable",
            Metric.AdOffers => "ad_offers",
            Metric.FailScreenAds => "fail_screen_ads",
            Metric.AdsWithheldFirstGame => "ads_withheld_first_game",
            Metric.AdsWithheldPerAttempt => "ads_withheld_per_attempt",
            Metric.AdsWithheldPerSession => "ads_withheld_per_session",
            Metric.AdsWithheldPerDay => "ads_withheld_per_day",
            Metric.FreeSpares => "free_spares",
            Metric.RescuedWins => "rescued_wins",
            Metric.RescuesCutShort => "rescues_cut_short",
            Metric.LivesSpent => "lives_spent",
            Metric.Blocks => "blocks",
            Metric.BlockedDays => "blocked_days",
            Metric.AttemptsLostToBlocks => "attempts_lost_to_blocks",
            Metric.LifeAds => "life_ads",
            Metric.LifeAdsWithheldLifeAdLimit => "life_ads_withheld_life_ad_limit",
            Metric.LifeAdsWithheldSharedCaps => "life_ads_withheld_shared_caps",
            Metric.InsightTaught => "insight_taught",
            Metric.InsightCharges => "insight_charges",
            Metric.InsightChargesLost => "insight_charges_lost",
            Metric.Peeks => "peeks",
            Metric.PeeksWantedWithoutCharge => "peeks_wanted_without_charge",
            Metric.CoveredLevelsWon => "covered_levels_won",
            Metric.CoveredLevelsWonAfterPeek => "covered_levels_won_after_peek",
            Metric.DailyPlayed => "daily_played",
            Metric.DailySolved => "daily_solved",
            Metric.DailySolvedFirstTry => "daily_solved_first_try",
            Metric.StreakRewards => "streak_rewards",
            Metric.RewardedAds => "rewarded_ads",
            Metric.DaysWithRewardedAds1 => "days_with_rewarded_ads_1",
            Metric.DaysWithRewardedAds2 => "days_with_rewarded_ads_2",
            Metric.DaysWithRewardedAds3 => "days_with_rewarded_ads_3",
            Metric.DaysWithRewardedAds4 => "days_with_rewarded_ads_4",
            Metric.DaysWithRewardedAds5 => "days_with_rewarded_ads_5",
            Metric.Interstitials => "interstitials",
            Metric.SkippedAdsRemoved => "skipped_ads_removed",
            Metric.SkippedAdsRemovedBySpend => "skipped_ads_removed_by_spend",
            Metric.SkippedOnboarding => "skipped_onboarding",
            Metric.SkippedFirstThreeDays => "skipped_first_three_days",
            Metric.SkippedRecentPurchase => "skipped_recent_purchase",
            Metric.SkippedRecentRewardedAd => "skipped_recent_rewarded_ad",
            Metric.SkippedRewardedAdDayLimit => "skipped_rewarded_ad_day_limit",
            Metric.SkippedInterstitialDayLimit => "skipped_interstitial_day_limit",
            Metric.SkippedTooSoon => "skipped_too_soon",
            Metric.SkippedTooFewWins => "skipped_too_few_wins",
            Metric.DaysCutByRewardedAdLimit => "days_cut_by_rewarded_ad_limit",
            Metric.StarterPacks => "starter_packs",
            Metric.GoldPacks => "gold_packs",
            Metric.RemoveAdsBought => "remove_ads_bought",
            Metric.Spend => "spend_minor_units",
            Metric.AdsRemovedBySpend => "ads_removed_by_spend",
            Metric.Skins => "skins",
            Metric.EndGold => "end_gold",
            Metric.EndLevel => "end_level",
            _ => throw new ArgumentOutOfRangeException(nameof(metric), metric, "Unknown metric."),
        };

        /// <summary>
        /// The metric that counts a won campaign level skipped for this reason. A campaign win is a win in a mode that may
        /// show one, so NotAWin and CompetitiveMode cannot come; they are refused as engine faults.
        /// </summary>
        public static Metric SkippedFor(InterstitialSkipReason reason) => reason switch
        {
            InterstitialSkipReason.AdsRemoved => Metric.SkippedAdsRemoved,
            InterstitialSkipReason.AdsRemovedBySpend => Metric.SkippedAdsRemovedBySpend,
            InterstitialSkipReason.Onboarding => Metric.SkippedOnboarding,
            InterstitialSkipReason.FirstThreeDays => Metric.SkippedFirstThreeDays,
            InterstitialSkipReason.RecentPurchase => Metric.SkippedRecentPurchase,
            InterstitialSkipReason.RecentRewardedAd => Metric.SkippedRecentRewardedAd,
            InterstitialSkipReason.RewardedAdDayLimit => Metric.SkippedRewardedAdDayLimit,
            InterstitialSkipReason.InterstitialDayLimit => Metric.SkippedInterstitialDayLimit,
            InterstitialSkipReason.TooSoonAfterLastInterstitial => Metric.SkippedTooSoon,
            InterstitialSkipReason.TooFewWinsSinceLastInterstitial => Metric.SkippedTooFewWins,
            _ => throw new InvalidOperationException("A won campaign level cannot be skipped for " + reason.ToString() + "."),
        };

        /// <summary>The metric that counts active days with at least this many rewarded ads (1-5).</summary>
        public static Metric DaysWithRewardedAds(int atLeast) => atLeast switch
        {
            1 => Metric.DaysWithRewardedAds1,
            2 => Metric.DaysWithRewardedAds2,
            3 => Metric.DaysWithRewardedAds3,
            4 => Metric.DaysWithRewardedAds4,
            5 => Metric.DaysWithRewardedAds5,
            _ => throw new ArgumentOutOfRangeException(nameof(atLeast), atLeast, "The rewarded ads' day cap is 5."),
        };
    }

    /// <summary>
    /// One simulated player's counts, and the gold its play earned on each active day and on each campaign day (an active
    /// day with a campaign attempt), in day order.
    /// </summary>
    public sealed class PlayerTally
    {
        private readonly long[] _counts = new long[Metrics.All.Count];
        private readonly List<int> _goldEarnedByActiveDay = new List<int>();
        private readonly List<int> _goldEarnedByCampaignDay = new List<int>();

        public long this[Metric metric] => _counts[Index(metric)];

        /// <summary>The gold play earned on each active day (wins, stars, the daily and the streak; never bought gold).</summary>
        public IReadOnlyList<int> GoldEarnedByActiveDay => _goldEarnedByActiveDay;

        /// <summary>The gold play earned on each campaign day, the days a player is still in the campaign.</summary>
        public IReadOnlyList<int> GoldEarnedByCampaignDay => _goldEarnedByCampaignDay;

        public void Add(Metric metric, long amount = 1)
        {
            if (amount < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(amount), amount, "A count only grows.");
            }

            _counts[Index(metric)] = checked(_counts[Index(metric)] + amount);
        }

        public void Set(Metric metric, long value) => _counts[Index(metric)] = value;

        /// <summary>Records an active day's earned gold, and among the campaign days too when it had a campaign attempt.</summary>
        public void RecordActiveDay(int goldEarned, bool campaignDay)
        {
            _goldEarnedByActiveDay.Add(goldEarned);
            if (campaignDay)
            {
                _goldEarnedByCampaignDay.Add(goldEarned);
            }
        }

        private static int Index(Metric metric)
        {
            int index = (int)metric;
            return index >= 0 && index < Metrics.All.Count
                ? index
                : throw new ArgumentOutOfRangeException(nameof(metric), metric, "Unknown metric.");
        }
    }
}
