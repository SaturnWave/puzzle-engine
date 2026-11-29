using System;
using System.Collections.Generic;
using System.Linq;
using PuzzleClient;
using PuzzleCore.Records;
using PuzzleCore.Rules;
using Xunit;

namespace PuzzleCore.Tests.Client
{
    /// <summary>
    /// Every rule of Interstitials.After (shared-design.md §4, the Interstitials row): a table with one row on each side of
    /// each rule's edge, the order in which the rules are checked, and enum values outside their sets.
    /// </summary>
    public sealed class InterstitialsTests
    {
        private static readonly InterstitialSlot Show = new InterstitialSlot.Show();

        /// <summary>
        /// A won Campaign level after onboarding, by a player without Remove Ads who has had the game for four days and
        /// bought nothing, with no rewarded ad and no interstitial today and the last interstitial an hour and five wins
        /// back: it breaks no rule, and each row of the table changes one thing.
        /// </summary>
        private static readonly LevelEndContext Clear = new LevelEndContext(
            Mode: PlayMode.Campaign,
            Outcome: new Outcome.Won(),
            Onboarding: OnboardingStage.Completed,
            Entitlement: AdEntitlement.Standard,
            Caps: new InterstitialCapState(
                SinceAccountCreated: Option.None<Duration>(),
                SinceFirstLaunch: Duration.FromDays(4),
                LastInterstitial: Option.Some(new SinceLastInterstitial(Duration.FromHours(1), new WonLevelCount(5))),
                SinceLastPurchase: Option.None<Duration>(),
                SinceLastRewardedAd: Option.None<Duration>(),
                InterstitialsThisUtcDay: new InterstitialCount(0),
                RewardedAdsThisUtcDay: new AdCount(0)));

        private static readonly IReadOnlyList<Row> Table = new[]
        {
            new Row("a won campaign level that breaks no rule", Clear, Show),

            new Row("Remove Ads owned", Clear with { Entitlement = AdEntitlement.AdsRemoved }, Skip(InterstitialSkipReason.AdsRemoved)),
            new Row("Remove Ads by spend", Clear with { Entitlement = AdEntitlement.AdsRemovedBySpend }, Skip(InterstitialSkipReason.AdsRemovedBySpend)),

            new Row("a fail with full bays", Clear with { Outcome = new Outcome.Failed(FailKind.SlotsFull) }, Skip(InterstitialSkipReason.NotAWin)),
            new Row("a fail with no legal move", Clear with { Outcome = new Outcome.Failed(FailKind.NoLegalMove) }, Skip(InterstitialSkipReason.NotAWin)),
            new Row("a level left in play: a retry, a quit or a concede", Clear with { Outcome = new Outcome.InPlay() }, Skip(InterstitialSkipReason.NotAWin)),

            new Row("a won DailyProof", Clear with { Mode = PlayMode.DailyProof }, Skip(InterstitialSkipReason.CompetitiveMode)),
            new Row("a won Competitive level", Clear with { Mode = PlayMode.Competitive }, Skip(InterstitialSkipReason.CompetitiveMode)),
            new Row("a won Casebook level", Clear with { Mode = PlayMode.Casebook }, Show),
            new Row("a won WeeklyTwist level", Clear with { Mode = PlayMode.WeeklyTwist }, Show),
            new Row("a won Siege level", Clear with { Mode = PlayMode.Siege }, Show),

            new Row("in onboarding", Clear with { Onboarding = OnboardingStage.InProgress }, Skip(InterstitialSkipReason.Onboarding)),

            new Row("no account, the first launch 72 hours less a second ago", WithCaps(caps => caps with { SinceFirstLaunch = LessASecond(Interstitials.FirstThreeDays) }), Skip(InterstitialSkipReason.FirstThreeDays)),
            new Row("no account, the first launch 72 hours ago", WithCaps(caps => caps with { SinceFirstLaunch = Interstitials.FirstThreeDays }), Show),
            new Row("an account 72 hours less a second old, the first launch long ago", WithCaps(caps => caps with { SinceAccountCreated = Option.Some(LessASecond(Interstitials.FirstThreeDays)) }), Skip(InterstitialSkipReason.FirstThreeDays)),
            new Row("an account 72 hours old, the first launch an hour ago", WithCaps(caps => caps with { SinceAccountCreated = Option.Some(Interstitials.FirstThreeDays), SinceFirstLaunch = Duration.FromHours(1) }), Show),

            new Row("a purchase 7 days less a second ago", WithCaps(caps => caps with { SinceLastPurchase = Option.Some(LessASecond(Interstitials.AfterPurchase)) }), Skip(InterstitialSkipReason.RecentPurchase)),
            new Row("a purchase 5 minutes less a second ago, K8's own window", WithCaps(caps => caps with { SinceLastPurchase = Option.Some(LessASecond(Duration.FromMinutes(5))) }), Skip(InterstitialSkipReason.RecentPurchase)),
            new Row("a purchase 7 days ago", WithCaps(caps => caps with { SinceLastPurchase = Option.Some(Interstitials.AfterPurchase) }), Show),

            new Row("a rewarded ad 5 minutes less a second ago", WithCaps(caps => caps with { SinceLastRewardedAd = Option.Some(LessASecond(Interstitials.AfterRewardedAd)) }), Skip(InterstitialSkipReason.RecentRewardedAd)),
            new Row("a rewarded ad 5 minutes ago", WithCaps(caps => caps with { SinceLastRewardedAd = Option.Some(Interstitials.AfterRewardedAd) }), Show),

            new Row("3 rewarded ads this UTC day", WithCaps(caps => caps with { RewardedAdsThisUtcDay = new AdCount(Interstitials.RewardedAdDayLimit) }), Skip(InterstitialSkipReason.RewardedAdDayLimit)),
            new Row("2 rewarded ads this UTC day", WithCaps(caps => caps with { RewardedAdsThisUtcDay = new AdCount(Interstitials.RewardedAdDayLimit - 1) }), Show),

            new Row("6 interstitials this UTC day", WithCaps(caps => caps with { InterstitialsThisUtcDay = new InterstitialCount(Interstitials.InterstitialDayLimit) }), Skip(InterstitialSkipReason.InterstitialDayLimit)),
            new Row("5 interstitials this UTC day", WithCaps(caps => caps with { InterstitialsThisUtcDay = new InterstitialCount(Interstitials.InterstitialDayLimit - 1) }), Show),

            new Row("the last interstitial 4 minutes less a second ago", WithLast(LessASecond(Interstitials.TimeBetween), wonLevels: 5), Skip(InterstitialSkipReason.TooSoonAfterLastInterstitial)),
            new Row("the last interstitial 4 minutes ago", WithLast(Interstitials.TimeBetween, wonLevels: 5), Show),

            new Row("2 won levels since the last interstitial", WithLast(Duration.FromHours(1), wonLevels: Interstitials.WonLevelsBetween - 1), Skip(InterstitialSkipReason.TooFewWinsSinceLastInterstitial)),
            new Row("3 won levels since the last interstitial", WithLast(Duration.FromHours(1), wonLevels: Interstitials.WonLevelsBetween), Show),
            new Row("no interstitial shown yet", WithCaps(caps => caps with { LastInterstitial = Option.None<SinceLastInterstitial>() }), Show),
        };

        public static TheoryData<string> Rows => new(Table.Select(row => row.Name));

        [Theory]
        [MemberData(nameof(Rows))]
        public void Each_rule_holds_the_interstitial_back_inside_its_edge_and_lets_it_through_at_its_edge(string row)
        {
            Row entry = Table.Single(candidate => candidate.Name == row);

            Assert.Equal(entry.Expected, Interstitials.After(entry.Context));
        }

        [Fact]
        public void The_table_has_a_row_for_every_skip_reason()
        {
            IEnumerable<InterstitialSkipReason> covered = Table
                .Select(row => row.Expected)
                .OfType<InterstitialSlot.Skip>()
                .Select(skip => skip.Reason);

            Assert.Equal(AllReasons(), covered.Distinct().OrderBy(reason => reason));
        }

        [Fact]
        public void A_level_that_breaks_every_rule_gives_each_reason_in_turn_as_the_rules_are_met_one_by_one()
        {
            LevelEndContext context = new LevelEndContext(
                Mode: PlayMode.DailyProof,
                Outcome: new Outcome.Failed(FailKind.SlotsFull),
                Onboarding: OnboardingStage.InProgress,
                Entitlement: AdEntitlement.AdsRemoved,
                Caps: new InterstitialCapState(
                    SinceAccountCreated: Option.Some(Duration.FromHours(1)),
                    SinceFirstLaunch: Duration.FromDays(30),
                    LastInterstitial: Option.Some(new SinceLastInterstitial(Duration.FromMinutes(1), new WonLevelCount(0))),
                    SinceLastPurchase: Option.Some(Duration.FromMinutes(1)),
                    SinceLastRewardedAd: Option.Some(Duration.FromMinutes(1)),
                    InterstitialsThisUtcDay: new InterstitialCount(6),
                    RewardedAdsThisUtcDay: new AdCount(3)));
            // The two Remove Ads reasons are two values of one input, so the first step swaps one for the other.
            var meetOneMore = new List<Func<LevelEndContext, LevelEndContext>>
            {
                c => c with { Entitlement = AdEntitlement.AdsRemovedBySpend },
                c => c with { Entitlement = AdEntitlement.Standard },
                c => c with { Outcome = new Outcome.Won() },
                c => c with { Mode = PlayMode.Campaign },
                c => c with { Onboarding = OnboardingStage.Completed },
                c => c with { Caps = c.Caps with { SinceAccountCreated = Option.Some(Duration.FromDays(30)) } },
                c => c with { Caps = c.Caps with { SinceLastPurchase = Option.None<Duration>() } },
                c => c with { Caps = c.Caps with { SinceLastRewardedAd = Option.None<Duration>() } },
                c => c with { Caps = c.Caps with { RewardedAdsThisUtcDay = new AdCount(0) } },
                c => c with { Caps = c.Caps with { InterstitialsThisUtcDay = new InterstitialCount(0) } },
                c => c with { Caps = c.Caps with { LastInterstitial = Option.Some(new SinceLastInterstitial(Duration.FromHours(1), new WonLevelCount(0))) } },
                c => c with { Caps = c.Caps with { LastInterstitial = Option.Some(new SinceLastInterstitial(Duration.FromHours(1), new WonLevelCount(3))) } },
            };

            var slots = new List<InterstitialSlot> { Interstitials.After(context) };
            foreach (Func<LevelEndContext, LevelEndContext> meet in meetOneMore)
            {
                context = meet(context);
                slots.Add(Interstitials.After(context));
            }

            Assert.Equal(AllReasons().Select(Skip).Append(Show), slots);
        }

        [Fact]
        public void The_table_has_a_row_for_every_play_mode()
        {
            // A mode added to PlayMode shows no interstitial until Interstitials names it; a row here makes that a decision.
            IEnumerable<PlayMode> covered = Table.Select(row => row.Context.Mode).Distinct().OrderBy(mode => mode);

            Assert.Equal(Enum.GetValues<PlayMode>().OrderBy(mode => mode), covered);
        }

        [Fact]
        public void An_enum_value_outside_its_set_shows_no_interstitial()
        {
            // A C# enum is not closed at run time, so a client can pass a cast or a corrupt saved value.
            Assert.Equal(Skip(InterstitialSkipReason.CompetitiveMode), Interstitials.After(Clear with { Mode = (PlayMode)99 }));
            Assert.Equal(Skip(InterstitialSkipReason.AdsRemoved), Interstitials.After(Clear with { Entitlement = (AdEntitlement)99 }));
            Assert.Equal(Skip(InterstitialSkipReason.Onboarding), Interstitials.After(Clear with { Onboarding = (OnboardingStage)99 }));
        }

        [Fact]
        public void The_limits_are_the_ones_k8_k24_and_q33_set()
        {
            Assert.Equal(72 * 3600, Interstitials.FirstThreeDays.Seconds);
            Assert.Equal(7 * 86400, Interstitials.AfterPurchase.Seconds);
            Assert.Equal(5 * 60, Interstitials.AfterRewardedAd.Seconds);
            Assert.Equal(4 * 60, Interstitials.TimeBetween.Seconds);
            Assert.Equal(3, Interstitials.RewardedAdDayLimit);
            Assert.Equal(6, Interstitials.InterstitialDayLimit);
            Assert.Equal(3, Interstitials.WonLevelsBetween);
        }

        private static IEnumerable<InterstitialSkipReason> AllReasons() =>
            Enum.GetValues<InterstitialSkipReason>().OrderBy(reason => reason);

        private static InterstitialSlot Skip(InterstitialSkipReason reason) => new InterstitialSlot.Skip(reason);

        private static Duration LessASecond(Duration duration) => new Duration(duration.Seconds - 1);

        private static LevelEndContext WithCaps(Func<InterstitialCapState, InterstitialCapState> change) =>
            Clear with { Caps = change(Clear.Caps) };

        private static LevelEndContext WithLast(Duration elapsed, int wonLevels) =>
            WithCaps(caps => caps with { LastInterstitial = Option.Some(new SinceLastInterstitial(elapsed, new WonLevelCount(wonLevels))) });

        private sealed record Row(string Name, LevelEndContext Context, InterstitialSlot Expected);
    }
}
