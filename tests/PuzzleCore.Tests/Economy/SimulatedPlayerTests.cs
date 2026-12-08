using PuzzleClient;
using PuzzleCore.Search;
using PuzzleEconomy;
using PuzzleMeta;
using Xunit;
using static PuzzleCore.Tests.Economy.EconomyFixtures;

namespace PuzzleCore.Tests.Economy
{
    /// <summary>
    /// The economy simulator's rules, one player at a time, on hand-made odds whose chances are 0 or the whole, so every
    /// count below follows from the rules alone. The comments walk through each case.
    /// </summary>
    public sealed class SimulatedPlayerTests
    {
        /// <summary>The bot fails every first attempt, with no near miss and no winnable rewind.</summary>
        private static readonly BotRuns FailsFirst = Runs();

        /// <summary>The bot fails every first attempt, always with a near miss of Yes.</summary>
        private static readonly BotRuns FailsWithNearMiss = Runs(nearMiss: 200);

        /// <summary>Onboarding that ends when level 150 is won: the last of day 4 at 30 levels a day, past the first 72 hours.</summary>
        private static readonly EconomySettings LateOnboarding = Settings with
        {
            Onboarding = new OnboardingRules(
                failOfferFrom: new LevelNumber(12), freeSparesFrom: new LevelNumber(5), freeSparesTo: new LevelNumber(11), freeSpares: 2,
                endsWhenWon: new LevelNumber(150), dailyOpensWhenWon: new LevelNumber(20)),
        };

        /// <summary>Many lives, so no block stops a day.</summary>
        private static readonly EconomySettings ManyLives = Settings with
        {
            Lives = new LivesRules(max: 100, refill: Duration.FromMinutes(30), startWhenWon: new LevelNumber(20), lifeAdsPerDay: 3),
        };

        [Fact]
        public void A_day_of_won_levels_earns_their_gold_and_stars_and_shows_no_interstitial_in_onboarding()
        {
            // Ten three-star wins of plain levels: 10 x (10 + 3 x 5) = 250 gold. Levels 1-10 are onboarding (until 20 is won).
            ProfileResult day = OnePlayer(Inputs(Campaign(30, 30, AlwaysWins), WinningGreybox, null, Profile(WinningGreybox)));

            Assert.Equal(10, day.Total(Metric.Attempts));
            Assert.Equal(10, day.Total(Metric.LevelsWon));
            Assert.Equal(100, day.Total(Metric.GoldFromPlainWins));
            Assert.Equal(150, day.Total(Metric.GoldFromStars));
            Assert.Equal(new[] { 250 }, day.GoldEarnedByActiveDay);
            Assert.Equal(10, day.Total(Metric.SkippedOnboarding));
            Assert.Equal(0, day.Total(Metric.Interstitials));
            Assert.Equal(0, day.Total(Metric.FailScreens));
            Assert.Equal(0, day.Total(Metric.LivesSpent));
            Assert.Equal(250, day.Total(Metric.EndGold));
            Assert.Equal(11, day.Total(Metric.EndLevel));
            Assert.Equal(1, day.Total(Metric.ActiveDays));
            Assert.Equal(1, day.Total(Metric.CampaignDays));
        }

        [Fact]
        public void Lives_start_full_once_level_20_is_won_go_one_a_failed_attempt_and_block_the_next_new_level_at_none()
        {
            // Levels 1-20 are won first time (20 attempts); from 21 every first attempt fails and every retry wins. Each of
            // levels 21-25 costs a life and two attempts (30 attempts), and its fail opens a fail screen until the session
            // has shown 4: the fifth fail shows the free retry alone. Level 26 is a new level with no life left and no
            // refill within half an hour: the block ends the session, and its last 10 planned attempts are lost.
            ProfileResult day = OnePlayer(Inputs(
                Campaign(40, 20, FailsFirst), WinningGreybox, null, Profile(WinningGreybox, play: Habits(attempts: 40), estimates: RetriesWin)));

            Assert.Equal(25, day.Total(Metric.LevelsWon));
            Assert.Equal(30, day.Total(Metric.Attempts));
            Assert.Equal(5, day.Total(Metric.LivesSpent));
            Assert.Equal(5, day.Total(Metric.FailedAttempts));
            Assert.Equal(4, day.Total(Metric.FailScreens));
            Assert.Equal(1, day.Total(Metric.FailScreensWithheldByCap));
            Assert.Equal(1, day.Total(Metric.Blocks));
            Assert.Equal(10, day.Total(Metric.AttemptsLostToBlocks));
            Assert.Equal(1, day.Total(Metric.BlockedDays));
            Assert.Equal(0, day.Total(Metric.LifeAds));
        }

        [Fact]
        public void A_life_ad_gives_one_life_within_the_shared_session_cap()
        {
            // As above, but the player watches every "+1 life" ad. Levels 26 and 27 each get a life from an ad; the third
            // card falls on the game session's 2 rewarded ads, so it shows none and blocks with 6 attempts left. Level 27
            // also teaches Insight.
            ProfileResult day = OnePlayer(Inputs(
                Campaign(40, 20, FailsFirst), WinningGreybox, null,
                Profile(WinningGreybox, play: Habits(attempts: 40), estimates: RetriesWin, meta: NoMeta with { LifeAd = new PerMille(PerMille.Whole) })));

            Assert.Equal(2, day.Total(Metric.LifeAds));
            Assert.Equal(2, day.Total(Metric.RewardedAds));
            Assert.Equal(1, day.Total(Metric.LifeAdsWithheldSharedCaps));
            Assert.Equal(27, day.Total(Metric.LevelsWon));
            Assert.Equal(7, day.Total(Metric.LivesSpent));
            Assert.Equal(1, day.Total(Metric.Blocks));
            Assert.Equal(6, day.Total(Metric.AttemptsLostToBlocks));
            Assert.Equal(3, day.Total(Metric.FailScreensWithheldByCap));
            Assert.Equal(1, day.Total(Metric.InsightTaught));
            Assert.Equal(3, day.Total(Metric.InsightCharges));
        }

        [Fact]
        public void Life_ads_stop_at_the_days_life_ad_limit()
        {
            // With one life ad a day, level 26 gets its life from an ad and level 27's card offers none: 8 attempts are lost.
            EconomySettings oneLifeAd = Settings with { Lives = new LivesRules(max: 5, refill: Duration.FromMinutes(30), startWhenWon: new LevelNumber(20), lifeAdsPerDay: 1) };
            ProfileResult day = OnePlayer(Inputs(
                Campaign(40, 20, FailsFirst), WinningGreybox, oneLifeAd,
                Profile(WinningGreybox, play: Habits(attempts: 40), estimates: RetriesWin, meta: NoMeta with { LifeAd = new PerMille(PerMille.Whole) })));

            Assert.Equal(1, day.Total(Metric.LifeAds));
            Assert.Equal(1, day.Total(Metric.LifeAdsWithheldLifeAdLimit));
            Assert.Equal(26, day.Total(Metric.LevelsWon));
            Assert.Equal(8, day.Total(Metric.AttemptsLostToBlocks));
        }

        [Fact]
        public void The_fail_screen_sells_through_the_shipped_offer_and_its_ad_stops_at_two_a_game_session()
        {
            // From level 21 every first attempt fails with a near miss, the player watches every ad and a spare always wins.
            // Levels 21 and 22: the screen sells the spare with an ad, which is watched and wins. Levels 23 and 24: the
            // session's 2 ads are used, so the screen sells the spare alone; the player buys nothing and wins the retry.
            // Level 25: the session's fifth fail shows no screen. Level 26 starts with no life: blocked, 2 attempts lost.
            ProfileResult day = OnePlayer(Inputs(
                Campaign(40, 20, FailsWithNearMiss), WinningGreybox, null,
                Profile(
                    WinningGreybox,
                    play: Habits(attempts: 30),
                    offers: NoOffers with { Ad = new PerMille(PerMille.Whole) },
                    estimates: RetriesWin with { WinAfterSpare = new PerMille(PerMille.Whole) })));

            Assert.Equal(2, day.Total(Metric.FailScreenAds));
            Assert.Equal(2, day.Total(Metric.RewardedAds));
            Assert.Equal(2, day.Total(Metric.AdOffers));
            Assert.Equal(2, day.Total(Metric.AdsWithheldPerSession));
            Assert.Equal((1, 1, 0), (day.Total(Metric.DaysWithRewardedAds1), day.Total(Metric.DaysWithRewardedAds2), day.Total(Metric.DaysWithRewardedAds3)));
            Assert.Equal(4, day.Total(Metric.SpareOffers));
            Assert.Equal(4, day.Total(Metric.FailScreens));
            Assert.Equal(1, day.Total(Metric.FailScreensWithheldByCap));
            Assert.Equal(2, day.Total(Metric.RescuedWins));
            Assert.Equal(3, day.Total(Metric.FailedAttempts));
            Assert.Equal(25, day.Total(Metric.LevelsWon));
            Assert.Equal(1, day.Total(Metric.LifeAdsWithheldSharedCaps));
            Assert.Equal(1, day.Total(Metric.Blocks));
            Assert.Equal(2, day.Total(Metric.AttemptsLostToBlocks));
        }

        [Fact]
        public void Spares_are_bought_with_gold_only_while_the_player_can_pay()
        {
            // 500 gold after 20 three-star wins. Levels 21-23: a spare at 150 each wins (1 star: 15 gold), leaving 95. Level
            // 24: the fourth screen sells a spare the player cannot pay. Levels 24-31 are won on retries, and level 32's first
            // attempt is the 40th. 500 - 450 + 11 x 15 = 215 gold at the end. Lives are many, so none blocks.
            EconomySettings manyLives = Settings with { Lives = new LivesRules(max: 100, refill: Duration.FromMinutes(30), startWhenWon: new LevelNumber(20), lifeAdsPerDay: 3) };
            ProfileResult day = OnePlayer(Inputs(
                Campaign(40, 20, FailsWithNearMiss), WinningGreybox, manyLives,
                Profile(
                    WinningGreybox,
                    play: Habits(attempts: 40),
                    offers: NoOffers with { Spare = new PerMille(PerMille.Whole) },
                    estimates: RetriesWin with { WinAfterSpare = new PerMille(PerMille.Whole) })));

            Assert.Equal(3, day.Total(Metric.SparesBought));
            Assert.Equal(450, day.Total(Metric.GoldOnSpares));
            Assert.Equal(1, day.Total(Metric.SparesWantedUnaffordable));
            Assert.Equal(3, day.Total(Metric.RescuedWins));
            Assert.Equal(31, day.Total(Metric.LevelsWon));
            Assert.Equal(215, day.Total(Metric.EndGold));
            Assert.Equal(4, day.Total(Metric.FailScreens));
            Assert.Equal(8, day.Total(Metric.FailScreensWithheldByCap));
            Assert.Equal(4, day.Total(Metric.AdOffers));
            Assert.Equal(0, day.Total(Metric.FailScreenAds));
        }

        [Fact]
        public void No_rewarded_ad_is_offered_before_the_first_game_ends_at_the_first_won_level()
        {
            // With the fail offer open from level 1, level 1's first attempt fails with a near miss: the screen sells the
            // spare, but no ad, as the first game ends only at the first won level (Q97). Level 2's fail, after that win,
            // gets the ad, which the player watches and wins with.
            EconomySettings offerFromTheStart = Settings with
            {
                Onboarding = new OnboardingRules(failOfferFrom: new LevelNumber(1), freeSparesFrom: new LevelNumber(5), freeSparesTo: new LevelNumber(11), freeSpares: 0, endsWhenWon: new LevelNumber(20), dailyOpensWhenWon: new LevelNumber(20)),
            };
            ProfileResult day = OnePlayer(Inputs(
                Campaign(10, 0, FailsWithNearMiss), WinningGreybox, offerFromTheStart,
                Profile(
                    WinningGreybox,
                    play: Habits(attempts: 3),
                    offers: NoOffers with { Ad = new PerMille(PerMille.Whole) },
                    estimates: RetriesWin with { WinAfterSpare = new PerMille(PerMille.Whole) })));

            Assert.Equal(1, day.Total(Metric.AdsWithheldFirstGame));
            Assert.Equal(1, day.Total(Metric.FailScreenAds));
            Assert.Equal(1, day.Total(Metric.AdOffers));
            Assert.Equal(2, day.Total(Metric.LevelsWon));
        }

        [Fact]
        public void Onboarding_gives_its_two_free_spares_before_the_fail_offer_opens()
        {
            // From level 5 every first attempt fails with a near miss. Levels 5 and 6 get the free spares and win; levels
            // 7-11 show no offer; levels 12 and 13 show the fail screen. 4 + 2 + 10 + 4 = 20 attempts.
            ProfileResult day = OnePlayer(Inputs(
                Campaign(30, 4, FailsWithNearMiss), WinningGreybox, null,
                Profile(WinningGreybox, play: Habits(attempts: 20), estimates: RetriesWin with { WinAfterSpare = new PerMille(PerMille.Whole) })));

            Assert.Equal(2, day.Total(Metric.FreeSpares));
            Assert.Equal(2, day.Total(Metric.RescuedWins));
            Assert.Equal(2, day.Total(Metric.FailScreens));
            Assert.Equal(13, day.Total(Metric.LevelsWon));
        }

        [Fact]
        public void Insight_is_taught_at_the_first_covered_fail_and_its_charges_are_spent_on_covered_retries_up_to_the_cap()
        {
            // From level 21 every level is covered, every first attempt fails and every retry wins and wants a peek. The
            // first fail teaches Insight with 3 charges; the retries of levels 21-24 peek with them (the third covered win
            // adds one); levels 25 and 26 want a peek with none held, and the sixth covered win adds one more.
            EconomySettings manyLives = Settings with { Lives = new LivesRules(max: 100, refill: Duration.FromMinutes(30), startWhenWon: new LevelNumber(20), lifeAdsPerDay: 3) };
            ProfileResult day = OnePlayer(Inputs(
                Campaign(40, 20, FailsFirst, LevelKind.Think), WinningGreybox, manyLives,
                Profile(WinningGreybox, play: Habits(attempts: 32), estimates: RetriesWin, meta: NoMeta with { PeekOnRetry = new PerMille(PerMille.Whole) })));

            Assert.Equal(1, day.Total(Metric.InsightTaught));
            Assert.Equal(5, day.Total(Metric.InsightCharges));
            Assert.Equal(4, day.Total(Metric.Peeks));
            Assert.Equal(2, day.Total(Metric.PeeksWantedWithoutCharge));
            Assert.Equal(6, day.Total(Metric.CoveredLevelsWon));
            Assert.Equal(4, day.Total(Metric.CoveredLevelsWonAfterPeek));
            Assert.Equal(0, day.Total(Metric.InsightChargesLost));
            Assert.Equal(26, day.Total(Metric.LevelsWon));
        }

        [Fact]
        public void Insight_is_taught_on_reaching_its_level_and_charges_earned_at_the_cap_are_lost()
        {
            // Plain wins only: reaching level 27 teaches Insight with 3 charges, the most a player holds.
            ProfileResult taught = OnePlayer(Inputs(Campaign(30, 30, AlwaysWins), WinningGreybox, null, Profile(WinningGreybox, play: Habits(attempts: 30))));

            // Covered wins from level 1 with Insight taught at level 1: every third win earns a charge the player cannot hold.
            EconomySettings taughtAtOnce = Settings with { Insight = new InsightRules(whenTaught: 3, coveredWinsPerCharge: 3, perDailySolved: 1, max: 3, taughtAtLevel: new LevelNumber(1)) };
            ProfileResult capped = OnePlayer(Inputs(Campaign(30, 0, AlwaysWins, LevelKind.Think), WinningGreybox, taughtAtOnce, Profile(WinningGreybox, play: Habits(attempts: 9))));

            Assert.Equal((1, 3), (taught.Total(Metric.InsightTaught), taught.Total(Metric.InsightCharges)));
            Assert.Equal(6, capped.Total(Metric.InsightCharges));
            Assert.Equal(3, capped.Total(Metric.InsightChargesLost));
        }

        [Fact]
        public void The_daily_opens_once_level_20_is_won_and_its_seventh_solve_pays_the_first_streak_reward_once()
        {
            // Day 0 wins the whole campaign, exactly levels 1-20; the daily opens then, so days 1-8 each solve it first
            // time. The seventh solve pays the 7-day total; the eighth pays no total again.
            ProfileResult days = OnePlayer(
                Inputs(Campaign(20, 20, AlwaysWins), WinningGreybox, null,
                    Profile(WinningGreybox, play: Habits(attempts: 20), meta: NoMeta with { Daily = new PerMille(PerMille.Whole) })),
                days: 9);

            Assert.Equal(8, days.Total(Metric.DailyPlayed));
            Assert.Equal(8, days.Total(Metric.DailySolved));
            Assert.Equal(8, days.Total(Metric.DailySolvedFirstTry));
            Assert.Equal(240, days.Total(Metric.GoldFromDaily));
            Assert.Equal(1, days.Total(Metric.StreakRewards));
            Assert.Equal(100, days.Total(Metric.GoldFromStreak));
            Assert.Equal(9, days.Total(Metric.ActiveDays));
            Assert.Equal(1, days.Total(Metric.CampaignDays));

            // Day 0 earned 20 x 25 gold in the campaign; days 1-6 and 8 the daily's 30, and day 7 its 30 and the streak's 100.
            Assert.Equal(new[] { 500 }, days.GoldEarnedByCampaignDay);
            Assert.Equal(500_000, days.GoldEarnedPerCampaignDayThousandths);
            Assert.Equal(new[] { 30, 30, 30, 30, 30, 30, 30, 130, 500 }, days.GoldEarnedByActiveDay);
        }

        [Theory]
        [InlineData(1, true)]
        [InlineData(3, false)]
        [InlineData(6, false)]
        public void The_rewarded_ad_day_limit_ends_the_days_interstitials_from_its_nth_ad(int limit, bool cuts)
        {
            // One session a day: from level 21 each first attempt fails with a near miss, and the session's first two fails
            // are rescued by a watched ad, so a day holds at most 2 rewarded ads. From day 3 interstitials may show; with
            // N = 1 the day's first ad ends them, while N = 3 or more is never reached.
            EconomySettings withLimit = Settings with { RewardedAdDayLimit = new RewardedAdDayLimit(limit) };
            ProfileResult days = OnePlayer(
                Inputs(Campaign(400, 20, FailsWithNearMiss), WinningGreybox, withLimit,
                    Profile(
                        WinningGreybox,
                        play: Habits(attempts: 30),
                        offers: NoOffers with { Ad = new PerMille(PerMille.Whole) },
                        estimates: RetriesWin with { WinAfterSpare = new PerMille(PerMille.Whole) })),
                days: 6);

            Assert.Equal(cuts, days.Total(Metric.SkippedRewardedAdDayLimit) > 0);
            Assert.Equal(cuts, days.Total(Metric.DaysCutByRewardedAdLimit) > 0);
            Assert.True(days.Total(Metric.RewardedAds) > 0);
        }

        [Fact]
        public void Interstitials_wait_for_onboarding_and_the_first_72_hours_then_keep_their_caps()
        {
            // 30 won levels a day: none in onboarding (levels 1-20, as the win that ends it still counts, Q124's reading 5) or
            // the first 72 hours, then at most 6 a day, 4 minutes and 3 wins apart. Day 3's session may still fall inside the
            // 72 hours; days 4 and 5 cannot.
            ProfileResult days = OnePlayer(Inputs(Campaign(300, 300, AlwaysWins), WinningGreybox, null, Profile(WinningGreybox, play: Habits(attempts: 30))), days: 6);

            Assert.Equal(20, days.Total(Metric.SkippedOnboarding));
            Assert.True(days.Total(Metric.SkippedFirstThreeDays) >= 70);
            Assert.InRange(days.Total(Metric.Interstitials), 12, 18);
            Assert.True(days.Total(Metric.SkippedTooSoon) + days.Total(Metric.SkippedTooFewWins) > 0);
        }

        [Fact]
        public void The_win_that_ends_onboarding_still_counts_as_onboarding_so_the_first_interstitial_follows_the_next_win()
        {
            // Four won levels a day, each taking 22 to 37 seconds (Q124, reading 5). Days 0-4 win levels 1-20, and level 20's
            // win on day 4, past the first 72 hours, still counts as onboarding. Level 21, day 5's first, shows the first
            // interstitial; levels 22-24 come less than 4 minutes after it.
            ProfileResult days = OnePlayer(
                Inputs(Campaign(40, 40, AlwaysWins), WinningGreybox, null, Profile(WinningGreybox, play: Habits(attempts: 4, attemptSeconds: 30))),
                days: 6);

            Assert.Equal(20, days.Total(Metric.SkippedOnboarding));
            Assert.Equal(0, days.Total(Metric.SkippedFirstThreeDays));
            Assert.Equal(1, days.Total(Metric.Interstitials));
            Assert.Equal(3, days.Total(Metric.SkippedTooSoon));
        }

        [Fact]
        public void A_payer_buys_Remove_Ads_and_the_starter_pack_once_and_owned_Remove_Ads_stops_every_interstitial()
        {
            // Remove Ads at the first shop visit (it waits for no interstitial), the starter pack at the first visit after
            // level 20 is won (day 1). Every win after the purchase is skipped for Remove Ads.
            Spending payer = new Spending(
                Purchasing: Purchasing.Payer, Starter: new PerMille(PerMille.Whole), TopUp: new PerMille(0), TopUpBelow: new Gold(0), PackIndex: 0, PurchasesPer30Days: 0,
                RemoveAds: new PerMille(PerMille.Whole), RemoveAdsAfterInterstitials: 0);
            ProfileResult days = OnePlayer(
                Inputs(Campaign(40, 40, AlwaysWins), WinningGreybox, null, Profile(WinningGreybox, play: Habits(sessions: 2, attempts: 15), spending: payer)),
                days: 2);

            Assert.Equal(1, days.Total(Metric.StarterPacks));
            Assert.Equal(1, days.Total(Metric.RemoveAdsBought));
            Assert.Equal(698, days.Total(Metric.Spend));
            Assert.Equal(600, days.Total(Metric.GoldFromStarterPack));
            Assert.Equal(0, days.Total(Metric.Interstitials));
            Assert.Equal(40, days.Total(Metric.SkippedAdsRemoved));
            Assert.Equal(0, days.Total(Metric.AdsRemovedBySpend));
        }

        [Fact]
        public void A_payer_who_ran_out_tops_up_and_a_spend_that_reaches_the_price_removes_ads()
        {
            // Every level fails first and wins its retry (one star, 15 gold). Level 12's screen sells a spare the player can
            // pay; level 13's, one it cannot. The next day's first shop visit buys the $4.99 pack, whose price alone reaches
            // Remove Ads'; one purchase in 30 days is the payer's limit.
            Spending payer = new Spending(
                Purchasing: Purchasing.Payer, Starter: new PerMille(0), TopUp: new PerMille(PerMille.Whole), TopUpBelow: new Gold(150), PackIndex: 1, PurchasesPer30Days: 1,
                RemoveAds: new PerMille(0), RemoveAdsAfterInterstitials: 0);
            ProfileResult days = OnePlayer(
                Inputs(Campaign(40, 0, FailsWithNearMiss), WinningGreybox, null,
                    Profile(WinningGreybox, play: Habits(sessions: 2, attempts: 14), estimates: RetriesWin, offers: NoOffers with { Spare = new PerMille(PerMille.Whole) }, spending: payer)),
                days: 2);

            Assert.Equal(1, days.Total(Metric.GoldPacks));
            Assert.Equal(499, days.Total(Metric.Spend));
            Assert.Equal(1700, days.Total(Metric.GoldFromPacks));
            Assert.Equal(1, days.Total(Metric.AdsRemovedBySpend));
        }

        [Fact]
        public void Skins_are_bought_with_gold_the_player_can_spare_up_to_the_catalogue()
        {
            // 250 gold a session; a skin at 100 is bought at a session's start while the catalogue of 2 lasts.
            EconomySettings cheapSkins = Settings with
            {
                Prices = Settings.Prices with { Skin = new Gold(100) },
                Products = new Products(Settings.Products.GoldPacks, Settings.Products.Starter, Settings.Products.RemoveAds, 2),
            };
            ProfileResult days = OnePlayer(
                Inputs(Campaign(60, 60, AlwaysWins), WinningGreybox, cheapSkins,
                    Profile(WinningGreybox, play: Habits(sessions: 2, attempts: 10), meta: NoMeta with { Skin = new PerMille(PerMille.Whole) })),
                days: 2);

            Assert.Equal(2, days.Total(Metric.Skins));
            Assert.Equal(200, days.Total(Metric.GoldOnSkins));
            Assert.Equal(1000 - 200, days.Total(Metric.EndGold));
        }

        [Fact]
        public void A_skin_is_bought_when_the_gold_held_is_exactly_its_price_and_the_reserve()
        {
            // The first session earns 250; the second's shop buys a skin at exactly 250, with no reserve to keep.
            EconomySettings skinAt250 = Settings with { Prices = Settings.Prices with { Skin = new Gold(250) } };
            ProfileResult day = OnePlayer(Inputs(
                Campaign(60, 60, AlwaysWins), WinningGreybox, skinAt250,
                Profile(WinningGreybox, play: Habits(sessions: 2, attempts: 10), meta: NoMeta with { Skin = new PerMille(PerMille.Whole) })));

            Assert.Equal(1, day.Total(Metric.Skins));
            Assert.Equal(250, day.Total(Metric.EndGold));
        }

        [Theory]
        [InlineData(0, false, 2)]
        [InlineData(1, false, 1)]
        [InlineData(0, true, 3)]
        [InlineData(1, true, 2)]
        [InlineData(2, true, 1)]
        public void A_rescued_wins_stars_follow_its_peak_by_the_levels_slack_and_the_rescue(int slack, bool rewind, int stars)
        {
            // Levels 1-20 are won at three stars (300 gold of stars); level 21's first attempt fails, and the rescue the player
            // buys wins. The tray was full at the fail, PeakPar plus the slack: a lone rewind's win peaks there, and a spare's
            // one bay above. Three stars at PeakPar, two one above it, one otherwise.
            BotRuns fails = rewind ? Runs(rewind: 200) : Runs(nearMiss: 200);
            OfferTakeUp buys = rewind ? NoOffers with { Rewind = new PerMille(PerMille.Whole) } : NoOffers with { Spare = new PerMille(PerMille.Whole) };
            Estimates rescuesWin = Plain with { WinAfterSpare = new PerMille(PerMille.Whole), WinAfterRewind = new PerMille(PerMille.Whole) };
            ProfileResult day = OnePlayer(Inputs(
                Campaign(40, 20, fails, slack: slack), WinningGreybox, null, Profile(WinningGreybox, play: Habits(attempts: 21), offers: buys, estimates: rescuesWin)));

            Assert.Equal(1, day.Total(Metric.RescuedWins));
            Assert.Equal(300 + 5 * stars, day.Total(Metric.GoldFromStars));
        }

        [Theory]
        [InlineData(0, 2)]
        [InlineData(1, 1)]
        [InlineData(2, 1)]
        public void A_rewind_that_wins_after_its_attempts_spare_failed_earns_the_spares_peak(int slack, int stars)
        {
            // Levels 1-20 are won at three stars (300 gold of stars); level 21's first attempt fails with a near miss and a
            // winnable rewind. The player buys the spare, which fails, then the rewind, which wins. The spare's bay was full at
            // the second fail, so the win peaks one bay above the tray, as a spare's own win does: the stars count every move
            // the attempt played (Q123).
            OfferTakeUp buysBoth = NoOffers with { Spare = new PerMille(PerMille.Whole), Rewind = new PerMille(PerMille.Whole) };
            Estimates onlyTheRewindWins = Plain with { WinAfterSpare = new PerMille(0), WinAfterRewind = new PerMille(PerMille.Whole) };
            ProfileResult day = OnePlayer(Inputs(
                Campaign(40, 20, Runs(nearMiss: 200, rewind: 200), slack: slack),
                WinningGreybox,
                null,
                Profile(WinningGreybox, play: Habits(attempts: 21), offers: buysBoth, estimates: onlyTheRewindWins)));

            Assert.Equal((1, 1), (day.Total(Metric.SparesBought), day.Total(Metric.RewindsBought)));
            Assert.Equal(1, day.Total(Metric.RescuedWins));
            Assert.Equal(300 + 5 * stars, day.Total(Metric.GoldFromStars));
        }

        [Fact]
        public void The_fail_screen_sells_the_rewind_for_an_ad_and_for_gold_at_its_own_price()
        {
            // From level 21 every first attempt fails with no near miss and a winnable rewind, so the screen sells the rewind
            // and its ad grants one. The player watches every ad and buys every rewind, and a rewind always wins (two stars at
            // slack 1). Levels 21 and 22 take the ad's rewind; levels 23 and 24, after the session's two ads, buy it at 50
            // gold; level 25's fail, the session's fifth, shows no screen, and its retry wins at one star.
            // 25 x 10 + 300 + 4 x 10 + 5 - 100 = 495 gold.
            ProfileResult day = OnePlayer(Inputs(
                Campaign(40, 20, Runs(rewind: 200)), WinningGreybox, null,
                Profile(
                    WinningGreybox,
                    play: Habits(attempts: 26),
                    offers: NoOffers with { Ad = new PerMille(PerMille.Whole), Rewind = new PerMille(PerMille.Whole) },
                    estimates: RetriesWin with { WinAfterRewind = new PerMille(PerMille.Whole) })));

            Assert.Equal((2, 2), (day.Total(Metric.FailScreenAds), day.Total(Metric.RewindsBought)));
            Assert.Equal(100, day.Total(Metric.GoldOnRewinds));
            Assert.Equal(4, day.Total(Metric.RescuedWins));
            Assert.Equal((4, 0), (day.Total(Metric.RewindOffers), day.Total(Metric.SpareOffers)));
            Assert.Equal(300 + (4 * 10) + 5, day.Total(Metric.GoldFromStars));
            Assert.Equal(495, day.Total(Metric.EndGold));
            Assert.Equal(25, day.Total(Metric.LevelsWon));
        }

        [Fact]
        public void A_second_fail_in_an_attempt_gets_its_own_screen_but_no_second_ad()
        {
            // From level 21 every first attempt fails with a near miss and a winnable rewind; the player watches every ad and
            // buys nothing, and no rescue wins. Level 21: the first screen's ad grants the spare, which fails; the second
            // screen sells the rewind with no ad, as the attempt has had its one, and the attempt fails; the retry wins.
            // Level 22 does the same with the session's second ad, on its third and fourth screens. Levels 23-25 show none.
            ProfileResult day = OnePlayer(Inputs(
                Campaign(40, 20, Runs(nearMiss: 200, rewind: 200)), WinningGreybox, null,
                Profile(WinningGreybox, play: Habits(attempts: 30), offers: NoOffers with { Ad = new PerMille(PerMille.Whole) }, estimates: RetriesWin)));

            Assert.Equal(2, day.Total(Metric.FailScreenAds));
            Assert.Equal(2, day.Total(Metric.AdsWithheldPerAttempt));
            Assert.Equal(4, day.Total(Metric.FailScreens));
            Assert.Equal(3, day.Total(Metric.FailScreensWithheldByCap));
            Assert.Equal((5, 0, 0), (day.Total(Metric.FailedAttempts), day.Total(Metric.RescuedWins), day.Total(Metric.RescuesCutShort)));
            Assert.Equal(25, day.Total(Metric.LevelsWon));
        }

        [Fact]
        public void An_attempt_ends_when_its_third_rescue_fails_too()
        {
            // Level 21's first attempt fails with a near miss and a winnable rewind; the player buys every rescue with gold, and
            // none wins. The first screen sells the spare (150), the second and the third the rewind (50 each); the third
            // rescue's fail ends the attempt, and the retry wins at one star. 500 - 250 + 15 = 265 gold.
            ProfileResult day = OnePlayer(Inputs(
                Campaign(40, 20, Runs(nearMiss: 200, rewind: 200)), WinningGreybox, null,
                Profile(
                    WinningGreybox,
                    play: Habits(attempts: 22),
                    offers: NoOffers with { Spare = new PerMille(PerMille.Whole), Rewind = new PerMille(PerMille.Whole) },
                    estimates: RetriesWin)));

            Assert.Equal((1, 2), (day.Total(Metric.SparesBought), day.Total(Metric.RewindsBought)));
            Assert.Equal(3, day.Total(Metric.FailScreens));
            Assert.Equal((1, 1), (day.Total(Metric.RescuesCutShort), day.Total(Metric.FailedAttempts)));
            Assert.Equal(265, day.Total(Metric.EndGold));
        }

        [Fact]
        public void After_the_first_interstitial_three_won_levels_come_between_two_when_levels_take_minutes()
        {
            // Thirty won levels a day, each taking five minutes or more, so the 4 minutes between interstitials always pass and
            // the 3 won levels decide. Level 150, day 4's last, ends onboarding, and its own win still counts as onboarding.
            // Day 5: level 151 shows the first interstitial, then two levels too few and one shown, five times, which reaches
            // the day's cap of 6; the cap holds back its last 14 levels.
            ProfileResult days = OnePlayer(
                Inputs(Campaign(400, 400, AlwaysWins), WinningGreybox, LateOnboarding, Profile(WinningGreybox, play: Habits(attempts: 30, attemptSeconds: 400))),
                days: 6);

            Assert.Equal(150, days.Total(Metric.SkippedOnboarding));
            Assert.Equal(6, days.Total(Metric.Interstitials));
            Assert.Equal(10, days.Total(Metric.SkippedTooFewWins));
            Assert.Equal(0, days.Total(Metric.SkippedTooSoon));
            Assert.Equal(14, days.Total(Metric.SkippedInterstitialDayLimit));
        }

        [Fact]
        public void A_payer_buys_Remove_Ads_once_it_has_seen_its_number_of_interstitials()
        {
            // As above, with a payer who buys Remove Ads at a shop visit once it has seen 6 interstitials: day 5 shows six, so
            // day 6's visit buys it, and none of day 6's 30 levels shows one.
            ProfileResult days = OnePlayer(
                Inputs(Campaign(400, 400, AlwaysWins), WinningGreybox, LateOnboarding,
                    Profile(WinningGreybox, play: Habits(attempts: 30, attemptSeconds: 400), spending: Payer(removeAds: PerMille.Whole, removeAdsAfterInterstitials: 6))),
                days: 7);

            Assert.Equal(1, days.Total(Metric.RemoveAdsBought));
            Assert.Equal(499, days.Total(Metric.Spend));
            Assert.Equal(6, days.Total(Metric.Interstitials));
            Assert.Equal(30, days.Total(Metric.SkippedAdsRemoved));
        }

        [Fact]
        public void A_payer_whose_spending_removed_ads_does_not_buy_Remove_Ads()
        {
            // Remove Ads costs $1.99 here, the starter pack's price, and onboarding ends when level 18 is won. Four levels a
            // day: on day 4 (levels 17-20), level 18's own win still counts as onboarding, level 19's shows the first
            // interstitial and level 20's comes too soon after it. Day 5's shop visit buys the starter pack, whose $1.99
            // removes the ads by spend, so the payer, who would buy Remove Ads after one interstitial, has no ads left to
            // remove.
            EconomySettings removeAdsAtStarterPrice = Settings with
            {
                Onboarding = new OnboardingRules(
                    failOfferFrom: new LevelNumber(12), freeSparesFrom: new LevelNumber(5), freeSparesTo: new LevelNumber(11), freeSpares: 2,
                    endsWhenWon: new LevelNumber(18), dailyOpensWhenWon: new LevelNumber(20)),
                Products = new Products(Settings.Products.GoldPacks, Settings.Products.Starter, Usd(199), Settings.Products.SkinsForGold),
            };
            ProfileResult days = OnePlayer(
                Inputs(Campaign(40, 40, AlwaysWins), WinningGreybox, removeAdsAtStarterPrice,
                    Profile(WinningGreybox, play: Habits(attempts: 4), spending: Payer(starter: PerMille.Whole, removeAds: PerMille.Whole, removeAdsAfterInterstitials: 1))),
                days: 6);

            Assert.Equal((1, 1), (days.Total(Metric.StarterPacks), days.Total(Metric.AdsRemovedBySpend)));
            Assert.Equal(1, days.Total(Metric.Interstitials));
            Assert.Equal(0, days.Total(Metric.RemoveAdsBought));
            Assert.Equal(199, days.Total(Metric.Spend));
        }

        [Fact]
        public void A_payer_tops_up_no_more_often_than_its_limit_in_30_days()
        {
            // Every level fails first with a near miss and wins its retry (15 gold); the player buys every spare it can pay,
            // and no spare wins, so it spends faster than it earns. Once it has run out it tops up with the $4.99 pack; run
            // out again within 30 days, it waits for them to pass before its second top-up.
            ProfileResult days = OnePlayer(
                Inputs(Campaign(400, 0, FailsWithNearMiss), WinningGreybox, ManyLives,
                    Profile(
                        WinningGreybox,
                        play: Habits(attempts: 14),
                        offers: NoOffers with { Spare = new PerMille(PerMille.Whole) },
                        estimates: RetriesWin,
                        spending: Payer(topUp: PerMille.Whole, topUpBelow: 150, packIndex: 1, purchasesPer30Days: 1))),
                days: 45);

            Assert.Equal(2, days.Total(Metric.GoldPacks));
            Assert.Equal(998, days.Total(Metric.Spend));
        }

        [Fact]
        public void A_payer_low_on_gold_tops_up_only_after_wanting_a_rescue_it_could_not_pay()
        {
            // The payer would top up below 1,000 gold, and holds less all three days, but wins every level: it never wants a
            // rescue it cannot pay, so it never runs out, and buys nothing.
            ProfileResult days = OnePlayer(
                Inputs(Campaign(40, 40, AlwaysWins), WinningGreybox, null,
                    Profile(WinningGreybox, play: Habits(attempts: 4), spending: Payer(topUp: PerMille.Whole, topUpBelow: 1000, purchasesPer30Days: 3))),
                days: 3);

            Assert.Equal(300, days.Total(Metric.EndGold));
            Assert.Equal(0, days.Total(Metric.GoldPacks));
        }

        [Fact]
        public void The_starter_pack_appears_at_the_first_shop_visit_once_level_20_is_won()
        {
            // The campaign is levels 1-20, all won in the first session; the second session's shop visit sells the starter pack.
            ProfileResult day = OnePlayer(Inputs(
                Campaign(20, 20, AlwaysWins), WinningGreybox, null,
                Profile(WinningGreybox, play: Habits(sessions: 2, attempts: 20), spending: Payer(starter: PerMille.Whole))));

            Assert.Equal(1, day.Total(Metric.StarterPacks));
            Assert.Equal(199, day.Total(Metric.Spend));
            Assert.Equal((20 * 25) + 600, day.Total(Metric.EndGold));
        }

        [Fact]
        public void No_life_goes_before_lives_start()
        {
            // Levels 1-10 each fail first and win their retry, before level 20 is won: no life is spent.
            ProfileResult day = OnePlayer(Inputs(Campaign(30, 0, FailsFirst), WinningGreybox, null, Profile(WinningGreybox, play: Habits(attempts: 20), estimates: RetriesWin)));

            Assert.Equal((10, 10), (day.Total(Metric.FailedAttempts), day.Total(Metric.LevelsWon)));
            Assert.Equal(0, day.Total(Metric.LivesSpent));
        }

        [Fact]
        public void A_day_blocked_at_its_first_attempt_is_still_a_campaign_day()
        {
            // One life, back after three days. Day 0 wins levels 1-20, loses the life on level 21 and wins its retry, then
            // level 22 is blocked. Day 1 is blocked at its first attempt: a campaign day the player could not play.
            EconomySettings oneSlowLife = Settings with
            {
                Lives = new LivesRules(max: 1, refill: Duration.FromDays(3), startWhenWon: new LevelNumber(20), lifeAdsPerDay: 3),
            };
            ProfileResult days = OnePlayer(
                Inputs(Campaign(40, 20, FailsFirst), WinningGreybox, oneSlowLife, Profile(WinningGreybox, play: Habits(attempts: 30), estimates: RetriesWin)),
                days: 2);

            Assert.Equal((2, 2, 2), (days.Total(Metric.CampaignDays), days.Total(Metric.BlockedDays), days.Total(Metric.Blocks)));
            Assert.Equal(21, days.Total(Metric.LevelsWon));
        }

        [Fact]
        public void A_day_off_is_not_played_and_the_first_day_always_is()
        {
            var never = new PlayHabits(ActiveDays: new PerMille(0), SessionsPerDay: Exactly(1), AttemptsPerSession: Exactly(5), QuitAfterFail: new PerMille(0), PlainAttempt: new Duration(60), CoveredAttempt: new Duration(60));
            ProfileResult days = OnePlayer(Inputs(Campaign(30, 30, AlwaysWins), WinningGreybox, null, Profile(WinningGreybox, play: never)), days: 5);

            Assert.Equal(1, days.Total(Metric.ActiveDays));
            Assert.Equal(5, days.Total(Metric.LevelsWon));
        }

        [Fact]
        public void A_level_without_three_star_wins_never_gives_three_stars_however_often_it_is_won()
        {
            // Every win of these levels is at two stars, so 12,000 wins earn 10 gold of stars each and never 15.
            var habits = new PlayHabits(ActiveDays: new PerMille(PerMille.Whole), SessionsPerDay: Exactly(10), AttemptsPerSession: Exactly(40), QuitAfterFail: new PerMille(0), PlainAttempt: new Duration(60), CoveredAttempt: new Duration(60));
            ProfileResult days = OnePlayer(
                Inputs(Table(12_000, _ => LevelKind.Plan, _ => Runs(twoStars: 200)), WinningGreybox, null, Profile(WinningGreybox, play: habits)),
                days: 30);

            Assert.Equal(12_000, days.Total(Metric.LevelsWon));
            Assert.Equal(12_000 * 10, days.Total(Metric.GoldFromStars));
        }

        [Fact]
        public void A_choice_at_none_per_mille_is_never_taken_however_often_it_is_offered()
        {
            // Covered levels whose every first attempt fails with a near miss and a winnable rewind, so each fail screen
            // sells the spare, the rewind and the ad, and each retry would want a peek. Ten sessions a day for 120 days give
            // thousands of offers, and a player whose every take-up is 0 takes none of them. Nor does it ever leave after a
            // fail: each of the 1,200 sessions plays its five levels and ends at the out-of-lives card.
            var never = new PlayHabits(ActiveDays: new PerMille(PerMille.Whole), SessionsPerDay: Exactly(10), AttemptsPerSession: Exactly(40), QuitAfterFail: new PerMille(0), PlainAttempt: new Duration(60), CoveredAttempt: new Duration(60));
            ProfileResult days = OnePlayer(
                Inputs(Campaign(6100, 20, Runs(nearMiss: 200, rewind: 200), LevelKind.Think), WinningGreybox, null, Profile(WinningGreybox, play: never, estimates: RetriesWin)),
                days: 120);

            Assert.True(days.Total(Metric.AdOffers) > 4000, "the ad is offered thousands of times");
            Assert.Equal(1200, days.Total(Metric.Blocks));
            Assert.Equal(0, days.Total(Metric.FailScreenAds));
            Assert.Equal(0, days.Total(Metric.SparesBought));
            Assert.Equal(0, days.Total(Metric.RewindsBought));
            Assert.Equal(0, days.Total(Metric.LifeAds));
            Assert.Equal(0, days.Total(Metric.Peeks));
            Assert.Equal(0, days.Total(Metric.PeeksWantedWithoutCharge));
        }
    }
}
