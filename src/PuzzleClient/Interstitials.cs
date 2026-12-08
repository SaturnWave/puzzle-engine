using PuzzleCore;
using PuzzleCore.Records;
using PuzzleCore.Rules;

namespace PuzzleClient
{
    /// <summary>
    /// Whether the player is still in onboarding, whose levels never show an interstitial. The difficulty pass sets which
    /// levels that is (TC7, P10), and the client works out which side of it the player is on. Closed set.
    /// </summary>
    public enum OnboardingStage
    {
        InProgress,
        Completed,
    }

    /// <summary>
    /// The last interstitial the player saw: how long ago it showed, and how many levels the player has won since, the
    /// level that just ended included. Only won levels count as completed games (Q33).
    /// </summary>
    public sealed record SinceLastInterstitial(Duration Elapsed, WonLevelCount WonLevels);

    /// <summary>
    /// The counts that K8, K24, T33 and Q34 need, as the shared client package keeps them when a level ends: the time
    /// since each moment, in whole seconds, and the counts of the UTC day, which rolls over at 00:00 UTC. Build it with
    /// named arguments: the four times share one unit.
    /// </summary>
    /// <param name="SinceAccountCreated">
    /// With an account, the time since the player's first days began, as the caller counts them; None when the player has
    /// no account, and the first days then begin at the first launch (Q34). By T33's default the caller passes the time
    /// since the server created the account, so an account made after the first launch starts the first days again.
    /// Covered Lot passes the longer of the account's age and the time since the app's first launch on this device
    /// (<paramref name="SinceFirstLaunch"/>), so its first days begin at the earlier of the two (Q122, reading 2).
    /// </param>
    /// <param name="SinceFirstLaunch">Since the app's first launch on this device.</param>
    /// <param name="LastInterstitial">The last interstitial shown; None before the first.</param>
    /// <param name="SinceLastPurchase">Since the player's last real-money purchase; None before the first.</param>
    /// <param name="SinceLastRewardedAd">Since the last rewarded ad the player watched; None before the first.</param>
    /// <param name="InterstitialsThisUtcDay">Interstitials shown so far this UTC day.</param>
    /// <param name="RewardedAdsThisUtcDay">Rewarded ads watched so far this UTC day.</param>
    public sealed record InterstitialCapState(
        Option<Duration> SinceAccountCreated,
        Duration SinceFirstLaunch,
        Option<SinceLastInterstitial> LastInterstitial,
        Option<Duration> SinceLastPurchase,
        Option<Duration> SinceLastRewardedAd,
        InterstitialCount InterstitialsThisUtcDay,
        AdCount RewardedAdsThisUtcDay);

    /// <summary>
    /// What an interstitial after a level is decided from, once the attempt is final (K24): the mode and outcome of the
    /// attempt, whether the player is in onboarding, the player's Remove Ads entitlement and the counts.
    /// </summary>
    public sealed record LevelEndContext(
        PlayMode Mode,
        Outcome Outcome,
        OnboardingStage Onboarding,
        AdEntitlement Entitlement,
        InterstitialCapState Caps);

    /// <summary>
    /// Why no interstitial shows after a level: one reason for each rule, in the order <see cref="Interstitials.After"/>
    /// checks them, so a level that breaks several rules gives the first. Closed set.
    /// </summary>
    public enum InterstitialSkipReason
    {
        /// <summary>The player owns Remove Ads (K8).</summary>
        AdsRemoved,

        /// <summary>The player's net spend has reached the price of Remove Ads (K24).</summary>
        AdsRemovedBySpend,

        /// <summary>The level was not won: interstitials come after wins only (Q32, Q33), never on the fail path.</summary>
        NotAWin,

        /// <summary>A DailyProof or Competitive result (K8, Q35).</summary>
        CompetitiveMode,

        /// <summary>The player is in onboarding (TC7).</summary>
        Onboarding,

        /// <summary>
        /// Within 72 hours of when the player's first days began: with an account, the start the caller passes in
        /// <see cref="InterstitialCapState.SinceAccountCreated"/>; with none, the first launch (K8, T33, Q34, Q122).
        /// </summary>
        FirstThreeDays,

        /// <summary>Within 7 days of a purchase (K24).</summary>
        RecentPurchase,

        /// <summary>Within 5 minutes of a rewarded ad (K8).</summary>
        RecentRewardedAd,

        /// <summary>
        /// The player has watched K24's N rewarded ads this UTC day, 3 to start (Q33), which ends interstitials for the
        /// rest of it. This is not the rewarded ads' own cap of 5 a day (Q4).
        /// </summary>
        RewardedAdDayLimit,

        /// <summary>The day's limit of interstitials, 6, has shown this UTC day (K8).</summary>
        InterstitialDayLimit,

        /// <summary>Less than 4 minutes since the last interstitial (K8).</summary>
        TooSoonAfterLastInterstitial,

        /// <summary>Fewer than 3 won levels since the last interstitial (K8, Q33).</summary>
        TooFewWinsSinceLastInterstitial,
    }

    /// <summary>Whether an interstitial shows after a level. Closed set.</summary>
    public abstract record InterstitialSlot
    {
        private InterstitialSlot()
        {
        }

        /// <summary>
        /// The interstitial may show. Whether one is loaded, and the 1 second with taps locked before it, are the client's
        /// (K24's placement, Q32).
        /// </summary>
        public sealed record Show : InterstitialSlot;

        /// <summary>No interstitial, for the first rule the level breaks.</summary>
        public sealed record Skip(InterstitialSkipReason Reason) : InterstitialSlot;
    }

    /// <summary>
    /// The interstitial rules of K8 and K24 (shared-design.md §7), with the differences both games make: after won levels
    /// only, never after a DailyProof or Competitive result, never in onboarding, and with no account the first days count
    /// from the first launch. A pure function of integer counts and enums: it never reads a clock (TC7). The ads SDK comes
    /// with the client (Covered Lot P15).
    /// </summary>
    public static class Interstitials
    {
        /// <summary>
        /// Once the player has watched this many rewarded ads in a UTC day, no interstitial for the rest of it: K24's N, 3 to
        /// start (Q33), which the economy simulator re-derives (Covered Lot P14).
        /// </summary>
        public const int RewardedAdDayLimit = 3;

        /// <summary>At most this many interstitials in a UTC day (K8).</summary>
        public const int InterstitialDayLimit = 6;

        /// <summary>Between two interstitials, at least this many won levels (K8's completed games, Q33).</summary>
        public const int WonLevelsBetween = 3;

        /// <summary>
        /// None in the first 72 hours (K8's first 3 days, from when the first days began, as
        /// <see cref="InterstitialCapState.SinceAccountCreated"/> says).
        /// </summary>
        public static Duration FirstThreeDays { get; } = Duration.FromHours(72);

        /// <summary>None for 7 days after each purchase (K24); K8's 5 minutes after a purchase lie inside them.</summary>
        public static Duration AfterPurchase { get; } = Duration.FromDays(7);

        /// <summary>None within 5 minutes after a rewarded ad (K8).</summary>
        public static Duration AfterRewardedAd { get; } = Duration.FromMinutes(5);

        /// <summary>Between two interstitials, at least 4 minutes (K8).</summary>
        public static Duration TimeBetween { get; } = Duration.FromMinutes(4);

        /// <summary>
        /// Whether an interstitial shows after a level, decided once the attempt is final: Show only after a won level that
        /// breaks no rule, otherwise Skip with the first rule it breaks, in <see cref="InterstitialSkipReason"/> order. So
        /// none comes on the fail path: a fail is not a win, and a rescue continues the attempt, which is decided only when
        /// it ends; a level won after a rescue counts as any won level. Only the one value of each input that allows an
        /// interstitial lets it through, so an enum value outside its set shows none.
        /// </summary>
        public static InterstitialSlot After(LevelEndContext context)
        {
            if (context.Entitlement == AdEntitlement.AdsRemovedBySpend)
            {
                return Skip(InterstitialSkipReason.AdsRemovedBySpend);
            }

            if (context.Entitlement != AdEntitlement.Standard)
            {
                return Skip(InterstitialSkipReason.AdsRemoved);
            }

            if (context.Outcome is not Outcome.Won)
            {
                return Skip(InterstitialSkipReason.NotAWin);
            }

            if (!AllowsInterstitials(context.Mode))
            {
                return Skip(InterstitialSkipReason.CompetitiveMode);
            }

            if (context.Onboarding != OnboardingStage.Completed)
            {
                return Skip(InterstitialSkipReason.Onboarding);
            }

            return AfterTheCaps(context.Caps);
        }

        /// <summary>The time and count caps, once a won level is otherwise free to show an interstitial.</summary>
        private static InterstitialSlot AfterTheCaps(InterstitialCapState caps)
        {
            if (SinceFirstDaysBegan(caps) < FirstThreeDays)
            {
                return Skip(InterstitialSkipReason.FirstThreeDays);
            }

            if (IsWithin(caps.SinceLastPurchase, AfterPurchase))
            {
                return Skip(InterstitialSkipReason.RecentPurchase);
            }

            if (IsWithin(caps.SinceLastRewardedAd, AfterRewardedAd))
            {
                return Skip(InterstitialSkipReason.RecentRewardedAd);
            }

            if (caps.RewardedAdsThisUtcDay.Value >= RewardedAdDayLimit)
            {
                return Skip(InterstitialSkipReason.RewardedAdDayLimit);
            }

            if (caps.InterstitialsThisUtcDay.Value >= InterstitialDayLimit)
            {
                return Skip(InterstitialSkipReason.InterstitialDayLimit);
            }

            if (caps.LastInterstitial.TryGet(out SinceLastInterstitial? last))
            {
                if (last.Elapsed < TimeBetween)
                {
                    return Skip(InterstitialSkipReason.TooSoonAfterLastInterstitial);
                }

                if (last.WonLevels.Value < WonLevelsBetween)
                {
                    return Skip(InterstitialSkipReason.TooFewWinsSinceLastInterstitial);
                }
            }

            return new InterstitialSlot.Show();
        }

        /// <summary>
        /// Whether a mode's results may be followed by an interstitial: every mode but the competitive ones, DailyProof and
        /// Competitive (K8, Q35). Siege, the alliance mode neither game plans, is not competitive. The modes that may are
        /// named, so a value outside the set, or a mode added later, shows none until it is named here.
        /// </summary>
        private static bool AllowsInterstitials(PlayMode mode) =>
            mode is PlayMode.Campaign or PlayMode.Casebook or PlayMode.WeeklyTwist or PlayMode.Siege;

        /// <summary>
        /// How long ago the first days began: the time the caller passes for an account, or with no account the time since
        /// the first launch (Q34). By T33's default the caller passes the account's age, so an account made after the first
        /// launch starts the first days again, and a new player on a device that someone used before still gets their own.
        /// Covered Lot passes the longer of the account's age and the time since the app's first launch on this device
        /// (SinceFirstLaunch), so its first days begin at the earlier of the two (Q122, reading 2).
        /// </summary>
        private static Duration SinceFirstDaysBegan(InterstitialCapState caps) => caps.SinceAccountCreated.Or(caps.SinceFirstLaunch);

        /// <summary>Whether a moment that may never have come lies less than a span back.</summary>
        private static bool IsWithin(Option<Duration> since, Duration span) => since.TryGet(out Duration elapsed) && elapsed < span;

        private static InterstitialSlot Skip(InterstitialSkipReason reason) => new InterstitialSlot.Skip(reason);
    }
}
