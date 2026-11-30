using System;
using System.Linq;
using PuzzleCore.Search;
using PuzzleEconomy;
using Xunit;
using static PuzzleCore.Tests.Economy.EconomyFixtures;

namespace PuzzleCore.Tests.Economy
{
    /// <summary>
    /// A profile's chances through the campaign: the bot's figures on the greybox couples, and the campaign's odds scaled
    /// by the profile's figures against them.
    /// </summary>
    public sealed class ChancesTests
    {
        // Two greybox forms: a warm-up level (left out from level 2 on) and one plain and one covered couple level each.
        private static readonly OddsTable FormA = Table(3, number => number == 3 ? LevelKind.Think : LevelKind.Plan, number => number switch
        {
            1 => Runs(threeStars: 200),
            2 => Runs(threeStars: 20, twoStars: 30, oneStar: 50, nearMiss: 60, rewind: 90),
            _ => Runs(twoStars: 40, oneStar: 60, nearMiss: 80, rewind: 20),
        });

        private static readonly OddsTable FormB = Table(3, number => number == 2 ? LevelKind.Think : LevelKind.Plan, number => number switch
        {
            1 => Runs(threeStars: 200),
            2 => Runs(twoStars: 20, oneStar: 80, nearMiss: 40, rewind: 60),
            _ => Runs(threeStars: 30, twoStars: 20, oneStar: 150, nearMiss: 0, rewind: 0),
        });

        [Fact]
        public void A_bots_greybox_figures_sum_both_forms_couple_levels_by_kind()
        {
            GreyboxSkill bot = GreyboxSkill.Of(new[] { FormA, FormB }, new LevelNumber(2), BotName);

            // Plain: form A's level 2 and form B's level 3: 300 wins of 400 runs, 50 three-star and 50 two-star wins, 100 fails
            // with 60 near misses and 90 winnable rewinds.
            Assert.Equal(new KindSkill(firstWin: new PerMille(750), retryWin: new PerMille(750), threeStars: new PerMille(166), twoStars: new PerMille(166), nearMiss: new PerMille(600), rewindWinnable: new PerMille(900)), bot.Plain);

            // Covered: form A's level 3 and form B's level 2: 200 wins of 400, no three stars, 60 two-star wins, 200 fails with
            // 120 near misses and 80 winnable rewinds.
            Assert.Equal(new KindSkill(firstWin: new PerMille(500), retryWin: new PerMille(500), threeStars: new PerMille(0), twoStars: new PerMille(300), nearMiss: new PerMille(600), rewindWinnable: new PerMille(400)), bot.Covered);
        }

        [Fact]
        public void A_bot_the_forms_do_not_all_have_is_refused()
        {
            Assert.Throws<ArgumentException>(() => GreyboxSkill.Of(new[] { FormA }, new LevelNumber(2), "Planner1"));
        }

        [Fact]
        public void A_profile_that_copies_its_bot_plays_the_bots_campaign_odds_exactly()
        {
            OddsTable campaign = Table(2, number => number == 1 ? LevelKind.Plan : LevelKind.Think, number => number == 1
                ? Runs(threeStars: 10, twoStars: 70, oneStar: 100, nearMiss: 15, rewind: 18)
                : Runs(twoStars: 50, oneStar: 50, nearMiss: 30, rewind: 70));
            GreyboxSkill bot = GreyboxSkill.Of(new[] { FormA, FormB }, new LevelNumber(2), BotName);

            ReadOnlyArray<LevelChances> chances = CampaignChances.For(Profile(FormA, estimates: Plain) with { Skill = new Skill(SkillBasis.Bots, BotName, bot.Plain, bot.Covered) }, campaign, bot);

            // Level 1: 180 of 200 won (900), 10 and 70 of 180 wins at three and two stars (55, 388), 15 and 18 of 20 fails.
            Assert.Equal(
                new LevelChances(new LevelNumber(1), LevelKind.Plan, 1, new PerMille(900), new PerMille(900), new PerMille(55), new PerMille(388), new PerMille(750), new PerMille(900)),
                chances[0]);
            Assert.Equal(
                new LevelChances(new LevelNumber(2), LevelKind.Think, 1, new PerMille(500), new PerMille(500), new PerMille(0), new PerMille(500), new PerMille(300), new PerMille(700)),
                chances[1]);
        }

        [Fact]
        public void A_profiles_figures_scale_the_campaigns_shares_kind_by_kind_held_to_the_whole()
        {
            OddsTable campaign = Table(2, number => number == 1 ? LevelKind.Plan : LevelKind.Think, number => number == 1
                ? Runs(threeStars: 150, twoStars: 30, oneStar: 0, nearMiss: 15, rewind: 18)
                : Runs(twoStars: 50, oneStar: 50, nearMiss: 30, rewind: 70));
            var bot = new GreyboxSkill(BotName, Figures(win: 750, retry: 750, three: 200, two: 300, nearMiss: 600, rewind: 900), Figures(win: 500, retry: 500, three: 0, two: 300, nearMiss: 600, rewind: 400));

            // The player fails plain levels twice as often as the bot (500 against 250) and retries them as the bot; it earns
            // twice its three-star share and has half again its near misses. Covered levels it fails half as often (250
            // against 500), retries better still (100), and has its near misses five thirds as often.
            PlayerProfile player = Profile(FormA, estimates: Plain) with
            {
                Skill = new Skill(
                    SkillBasis.Testers,
                    BotName,
                    Figures(win: 500, retry: 750, three: 400, two: 300, nearMiss: 900, rewind: 900),
                    Figures(win: 750, retry: 900, three: 0, two: 300, nearMiss: 1000, rewind: 400)),
            };

            ReadOnlyArray<LevelChances> chances = CampaignChances.For(player, campaign, bot);

            Assert.Equal((800, 900), (chances[0].FirstWin.Value, chances[0].RetryWin.Value));   // fail 100 x 500/250 = 200; retry 100 x 250/250
            Assert.Equal((1000, 0), (chances[0].ThreeStars.Value, chances[0].TwoStars.Value));  // 833 x 400/200, held to 1000; two keeps what three leaves
            Assert.Equal(1000, chances[0].NearMiss.Value);                                      // 750 x 900/600 = 1125, held to 1000
            Assert.Equal(900, chances[0].RewindWinnable.Value);                                 // 900 x 900/900
            Assert.Equal((750, 900), (chances[1].FirstWin.Value, chances[1].RetryWin.Value));   // fail 500 x 250/500; retry 500 x 100/500
            Assert.Equal(500, chances[1].NearMiss.Value);                                       // 300 x 1000/600
            Assert.Equal((0, 500), (chances[1].ThreeStars.Value, chances[1].TwoStars.Value));  // zero against zero stays zero
        }

        [Fact]
        public void A_retry_wins_at_least_the_profiles_floor()
        {
            OddsTable neverWon = Table(1, _ => LevelKind.Plan, _ => Runs());
            var bot = new GreyboxSkill(BotName, Figures(win: 750, retry: 750, three: 0, two: 0, nearMiss: 0, rewind: 0), Figures(win: 500, retry: 500, three: 0, two: 0, nearMiss: 0, rewind: 0));
            PlayerProfile floored = Profile(FormA, estimates: Plain with { RetryWinFloor = new PerMille(150) }) with
            {
                Skill = new Skill(SkillBasis.Bots, BotName, bot.Plain, bot.Covered),
            };

            LevelChances chances = CampaignChances.For(floored, neverWon, bot)[0];

            Assert.Equal((0, 150), (chances.FirstWin.Value, chances.RetryWin.Value));
        }

        [Fact]
        public void A_share_cannot_be_scaled_from_a_bot_figure_of_zero()
        {
            OddsTable starry = Table(1, _ => LevelKind.Think, _ => Runs(threeStars: 1, oneStar: 99));
            var bot = new GreyboxSkill(BotName, Figures(win: 750, retry: 750, three: 0, two: 0, nearMiss: 0, rewind: 0), Figures(win: 500, retry: 500, three: 0, two: 300, nearMiss: 600, rewind: 400));
            PlayerProfile player = Profile(FormA, estimates: Plain) with
            {
                Skill = new Skill(SkillBasis.Testers, BotName, bot.Plain, Figures(win: 500, retry: 500, three: 10, two: 300, nearMiss: 600, rewind: 400)),
            };

            Assert.Throws<ArgumentException>(() => CampaignChances.For(player, starry, bot));
        }

        private static KindSkill Figures(int win, int retry, int three, int two, int nearMiss, int rewind) => new KindSkill(
            firstWin: new PerMille(win),
            retryWin: new PerMille(retry),
            threeStars: new PerMille(three),
            twoStars: new PerMille(two),
            nearMiss: new PerMille(nearMiss),
            rewindWinnable: new PerMille(rewind));
    }
}
