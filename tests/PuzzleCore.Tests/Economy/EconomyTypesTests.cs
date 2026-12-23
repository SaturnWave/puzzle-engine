using System;
using System.Linq;
using PuzzleClient;
using PuzzleCore.Randomness;
using PuzzleCore.Records;
using PuzzleCore.Rules;
using PuzzleEconomy;
using PuzzleMeta;
using Xunit;
using static PuzzleCore.Tests.Economy.EconomyFixtures;

namespace PuzzleCore.Tests.Economy
{
    /// <summary>The economy simulator's small types: K24's N over the shipped rule, count weights, level numbers, the settings' checks and the streams.</summary>
    public sealed class EconomyTypesTests
    {
        [Fact]
        public void The_shipped_limit_hands_the_rule_the_count_unchanged()
        {
            Assert.Equal(Interstitials.RewardedAdDayLimit, RewardedAdDayLimit.Shipped.Ads);
            Assert.All(Enumerable.Range(0, 12), watched => Assert.Equal(watched, RewardedAdDayLimit.Shipped.AsTheRuleSees(new AdCount(watched)).Value));
        }

        [Theory]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        [InlineData(4)]
        [InlineData(5)]
        [InlineData(6)]
        public void Any_limit_makes_the_shipped_rule_skip_for_the_day_from_that_many_ads_on_and_never_before(int limit)
        {
            var dayLimit = new RewardedAdDayLimit(limit);
            for (int watched = 0; watched <= 8; watched++)
            {
                InterstitialSlot slot = Interstitials.After(FreeToShow(dayLimit.AsTheRuleSees(new AdCount(watched))));

                if (watched >= limit)
                {
                    Assert.Equal(new InterstitialSlot.Skip(InterstitialSkipReason.RewardedAdDayLimit), slot);
                }
                else
                {
                    Assert.IsType<InterstitialSlot.Show>(slot);
                }
            }
        }

        [Fact]
        public void A_limit_of_no_ad_is_refused()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new RewardedAdDayLimit(0));
        }

        [Theory]
        [InlineData(0, 1)]
        [InlineData(99, 1)]
        [InlineData(100, 2)]
        [InlineData(399, 2)]
        [InlineData(400, 4)]
        [InlineData(999, 4)]
        public void Count_weights_give_the_count_whose_running_weight_passes_the_roll(int roll, int count)
        {
            var weights = new CountWeights(ReadOnlyArray.Of(100, 300, 0, 600));

            Assert.Equal(count, weights.CountAt(roll));
            Assert.Equal(1 * 100 + 2 * 300 + 4 * 600, weights.MeanThousandths);
        }

        [Fact]
        public void Count_weights_add_up_to_the_whole_and_rolls_lie_in_0_999()
        {
            Assert.Throws<ArgumentException>(() => new CountWeights(ReadOnlyArray.Of(500, 400)));
            Assert.Throws<ArgumentException>(() => new CountWeights(ReadOnlyArray.Of(1100, -100)));
            Assert.Throws<ArgumentException>(() => new CountWeights(ReadOnlyArray.Empty<int>()));
            Assert.Throws<ArgumentOutOfRangeException>(() => Exactly(2).CountAt(1000));
            Assert.Throws<ArgumentOutOfRangeException>(() => Exactly(2).CountAt(-1));
        }

        [Fact]
        public void Levels_are_numbered_from_1_and_ordered()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new LevelNumber(0));
            Assert.True(new LevelNumber(12) < new LevelNumber(20));
            Assert.True(new LevelNumber(20) >= new LevelNumber(20));
            Assert.Equal(new LevelNumber(13), new LevelNumber(12).Next);
        }

        [Fact]
        public void The_settings_refuse_what_the_design_cannot_mean()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new LivesRules(max: 0, refill: Duration.FromMinutes(30), startWhenWon: new LevelNumber(20), lifeAdsPerDay: 3));
            Assert.Throws<ArgumentOutOfRangeException>(() => new LivesRules(max: 5, refill: new Duration(0), startWhenWon: new LevelNumber(20), lifeAdsPerDay: 3));
            Assert.Throws<ArgumentOutOfRangeException>(() => new InsightRules(whenTaught: 4, coveredWinsPerCharge: 3, perDailySolved: 1, max: 3, taughtAtLevel: new LevelNumber(27)));
            Assert.Throws<ArgumentOutOfRangeException>(() => new InsightRules(whenTaught: 3, coveredWinsPerCharge: 0, perDailySolved: 1, max: 3, taughtAtLevel: new LevelNumber(27)));
            Assert.Throws<ArgumentOutOfRangeException>(() => new StreakReward(0, new Gold(100)));
            Assert.Throws<ArgumentException>(() => new GoldRewards(plainWin: new Gold(10), coveredWin: new Gold(20), perStar: new Gold(5), dailyLot: new Gold(30), streak: ReadOnlyArray.Of(new StreakReward(30, new Gold(1)), new StreakReward(7, new Gold(1)))));
            Assert.Throws<ArgumentException>(() => new GoldRewards(plainWin: new Gold(10), coveredWin: new Gold(20), perStar: new Gold(5), dailyLot: new Gold(30), streak: ReadOnlyArray.Of(new StreakReward(7, new Gold(1)), new StreakReward(7, new Gold(1)))));
            Assert.Throws<ArgumentException>(() => new OnboardingRules(failOfferFrom: new LevelNumber(12), freeSparesFrom: new LevelNumber(11), freeSparesTo: new LevelNumber(5), freeSpares: 2, endsWhenWon: new LevelNumber(20), dailyOpensWhenWon: new LevelNumber(20)));
            Assert.Throws<ArgumentException>(() => new Products(ReadOnlyArray.Empty<GoldPack>(), Settings.Products.Starter, Usd(499), 8));
            Assert.Throws<ArgumentException>(() => new Products(ReadOnlyArray.Of(Pack("a", 600, 199), Pack("a", 1700, 499)), Settings.Products.Starter, Usd(499), 8));
            Assert.Throws<ArgumentException>(() => new Products(
                ReadOnlyArray.Of(Pack("a", 600, 199)), new StarterPack(new Gold(600), new Money(new CurrencyCode("EUR"), 199)), Usd(499), 8));
            Assert.Throws<ArgumentOutOfRangeException>(() => new Products(ReadOnlyArray.Of(Pack("a", 600, 199)), Settings.Products.Starter, Usd(499), -1));
        }

        [Fact]
        public void Only_free_spare_levels_offer_one()
        {
            OnboardingRules onboarding = Settings.Onboarding;

            Assert.Equal(new[] { 5, 6, 7, 8, 9, 10, 11 }, Enumerable.Range(1, 20).Where(level => onboarding.OffersFreeSpareOn(new LevelNumber(level))));
        }

        [Fact]
        public void The_win_that_ends_onboarding_still_ends_inside_it()
        {
            // Onboarding ends when level 20 is won, and that win is still judged as onboarding (Q124, reading 5).
            OnboardingRules onboarding = Settings.Onboarding;

            Assert.Equal(Enumerable.Range(1, 20), Enumerable.Range(1, 40).Where(level => onboarding.StageAtTheEndOf(new LevelNumber(level)) == OnboardingStage.InProgress));
            Assert.Equal(OnboardingStage.Completed, onboarding.StageAtTheEndOf(new LevelNumber(21)));
        }

        [Fact]
        public void Each_player_day_and_purpose_has_its_own_stream_keyed_by_its_fixed_name()
        {
            uint First(string profile, int player, int day, EconomyPurpose purpose) => EconomyStreams.For(seed: TestSeed, profile: profile, player: player, day: day, purpose: purpose).NextUInt32();

            Assert.Equal(First("regular", 3, 9, EconomyPurpose.Play), First("regular", 3, 9, EconomyPurpose.Play));
            Assert.NotEqual(First("regular", 3, 9, EconomyPurpose.Play), First("regular", 3, 9, EconomyPurpose.Shop));
            Assert.NotEqual(First("regular", 3, 9, EconomyPurpose.Play), First("regular", 3, 10, EconomyPurpose.Play));
            Assert.NotEqual(First("regular", 3, 9, EconomyPurpose.Play), First("regular", 4, 9, EconomyPurpose.Play));
            Assert.NotEqual(First("regular", 3, 9, EconomyPurpose.Play), First("casual", 3, 9, EconomyPurpose.Play));
            Assert.Equal(new[] { "Days", "Play", "Daily", "Shop" }, Enum.GetValues<EconomyPurpose>().Select(EconomyStreams.NameOf));

            // The key text, derived as the engine derives every stream.
            ulong mixer = TestSeed.Value ^ SeedDerivation.Fnv1a64("Economy|regular:3:9:Play");
            ulong state = SeedDerivation.SplitMix64(ref mixer);
            ulong sequence = SeedDerivation.SplitMix64(ref mixer);
            Assert.Equal(Pcg32.Seeded(state, sequence).NextUInt32(), First("regular", 3, 9, EconomyPurpose.Play));
        }

        /// <summary>A won campaign level past onboarding and every cap but the day's rewarded ads, which come as given.</summary>
        private static LevelEndContext FreeToShow(AdCount rewardedAdsSeen) => new LevelEndContext(
            PlayMode.Campaign,
            new Outcome.Won(),
            OnboardingStage.Completed,
            AdEntitlement.Standard,
            new InterstitialCapState(
                SinceAccountCreated: Option.None<Duration>(),
                SinceFirstLaunch: Duration.FromDays(10),
                LastInterstitial: Option.None<SinceLastInterstitial>(),
                SinceLastPurchase: Option.None<Duration>(),
                SinceLastRewardedAd: Option.Some(Duration.FromHours(1)),
                InterstitialsThisUtcDay: new InterstitialCount(0),
                RewardedAdsThisUtcDay: rewardedAdsSeen));
    }
}
