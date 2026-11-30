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
            EconomySettings oneLifeAd = Settings with { Lives = new LivesRules(5, Duration.FromMinutes(30), new LevelNumber(20), 1) };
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
            EconomySettings manyLives = Settings with { Lives = new LivesRules(100, Duration.FromMinutes(30), new LevelNumber(20), 3) };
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
            EconomySettings manyLives = Settings with { Lives = new LivesRules(100, Duration.FromMinutes(30), new LevelNumber(20), 3) };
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
            EconomySettings taughtAtOnce = Settings with { Insight = new InsightRules(3, 3, 1, 3, new LevelNumber(1)) };
            ProfileResult capped = OnePlayer(Inputs(Campaign(30, 0, AlwaysWins, LevelKind.Think), WinningGreybox, taughtAtOnce, Profile(WinningGreybox, play: Habits(attempts: 9))));

            Assert.Equal((1, 3), (taught.Total(Metric.InsightTaught), taught.Total(Metric.InsightCharges)));
            Assert.Equal(6, capped.Total(Metric.InsightCharges));
            Assert.Equal(3, capped.Total(Metric.InsightChargesLost));
        }

        [Fact]
        public void The_daily_opens_once_level_20_is_won_and_its_seventh_solve_pays_the_first_streak_reward()
        {
            // Day 0 wins the whole 25-level campaign; the daily opens then, so days 1-7 each solve it first time.
            ProfileResult week = OnePlayer(
                Inputs(Campaign(25, 25, AlwaysWins), WinningGreybox, null,
                    Profile(WinningGreybox, play: Habits(attempts: 25), meta: NoMeta with { Daily = new PerMille(PerMille.Whole) })),
                days: 8);

            Assert.Equal(7, week.Total(Metric.DailyPlayed));
            Assert.Equal(7, week.Total(Metric.DailySolved));
            Assert.Equal(7, week.Total(Metric.DailySolvedFirstTry));
            Assert.Equal(210, week.Total(Metric.GoldFromDaily));
            Assert.Equal(1, week.Total(Metric.StreakRewards));
            Assert.Equal(100, week.Total(Metric.GoldFromStreak));
            Assert.Equal(8, week.Total(Metric.ActiveDays));
            Assert.Equal(1, week.Total(Metric.CampaignDays));

            // Day 0 earned 25 x 25 gold in the campaign; days 1-6 the daily's 30, and day 7 its 30 and the streak's 100.
            Assert.Equal(new[] { 625 }, week.GoldEarnedByCampaignDay);
            Assert.Equal(625_000, week.GoldEarnedPerCampaignDayThousandths);
            Assert.Equal(new[] { 30, 30, 30, 30, 30, 30, 130, 625 }, week.GoldEarnedByActiveDay);
        }

        [Fact]
        public void Interstitials_wait_for_onboarding_and_the_first_72_hours_then_keep_their_caps()
        {
            // 30 won levels a day: none in onboarding (levels 1-19; level 20's win ends it) or the first 72 hours, then at
            // most 6 a day, 4 minutes and 3 wins apart. Day 3's session may still fall inside the 72 hours; days 4 and 5 cannot.
            ProfileResult days = OnePlayer(Inputs(Campaign(300, 300, AlwaysWins), WinningGreybox, null, Profile(WinningGreybox, play: Habits(attempts: 30))), days: 6);

            Assert.Equal(19, days.Total(Metric.SkippedOnboarding));
            Assert.True(days.Total(Metric.SkippedFirstThreeDays) >= 70);
            Assert.InRange(days.Total(Metric.Interstitials), 12, 18);
            Assert.True(days.Total(Metric.SkippedTooSoon) + days.Total(Metric.SkippedTooFewWins) > 0);
        }

        [Fact]
        public void A_payer_buys_Remove_Ads_and_the_starter_pack_once_and_owned_Remove_Ads_stops_every_interstitial()
        {
            // Remove Ads at the first shop visit (it waits for no interstitial), the starter pack at the first visit after
            // level 20 is won (day 1). Every win after the purchase is skipped for Remove Ads.
            Spending payer = new Spending(
                Purchasing.Payer, new PerMille(PerMille.Whole), new PerMille(0), new Gold(0), PackIndex: 0, PurchasesPer30Days: 0,
                new PerMille(PerMille.Whole), RemoveAdsAfterInterstitials: 0);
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
                Purchasing.Payer, new PerMille(0), new PerMille(PerMille.Whole), new Gold(150), PackIndex: 1, PurchasesPer30Days: 1,
                new PerMille(0), RemoveAdsAfterInterstitials: 0);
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
        public void A_day_off_is_not_played_and_the_first_day_always_is()
        {
            var never = new PlayHabits(new PerMille(0), Exactly(1), Exactly(5), new PerMille(0), new Duration(60), new Duration(60));
            ProfileResult days = OnePlayer(Inputs(Campaign(30, 30, AlwaysWins), WinningGreybox, null, Profile(WinningGreybox, play: never)), days: 5);

            Assert.Equal(1, days.Total(Metric.ActiveDays));
            Assert.Equal(5, days.Total(Metric.LevelsWon));
        }
    }
}
