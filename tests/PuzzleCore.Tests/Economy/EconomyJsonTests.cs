using System;
using System.IO;
using System.Linq;
using PuzzleCore.Json;
using PuzzleCore.Tests.Support;
using PuzzleEconomy;
using PuzzleMeta;
using Xunit;

namespace PuzzleCore.Tests.Economy
{
    /// <summary>The economy simulator's two files, read strictly: the committed ones, and each kind of mistake with its JSON path.</summary>
    public sealed class EconomyJsonTests
    {
        private static readonly string SettingsText = File.ReadAllText(RepositoryLayout.FullPath("packs/jam/economy/economy.settings.json"));

        private static readonly string ProfilesText = File.ReadAllText(RepositoryLayout.FullPath("packs/jam/economy/economy.profiles.json"));

        [Fact]
        public void The_committed_settings_hold_P14s_starting_numbers()
        {
            EconomySettingsFile file = Assert.IsType<EconomyReadResult<EconomySettingsFile>.Read>(EconomyJson.ReadSettings(SettingsText)).Value;
            EconomySettings settings = file.Settings;

            Assert.Equal(EconomyFixtures.Settings.Rewards.Streak, settings.Rewards.Streak);
            Assert.Equal(
                (10, 20, 5, 30),
                (settings.Rewards.PlainWin.Value, settings.Rewards.CoveredWin.Value, settings.Rewards.PerStar.Value, settings.Rewards.DailyLot.Value));
            Assert.Equal(EconomyFixtures.Settings.Prices, settings.Prices);
            Assert.Equal(EconomyFixtures.Settings.Lives, settings.Lives);
            Assert.Equal(EconomyFixtures.Settings.Insight, settings.Insight);
            Assert.Equal(EconomyFixtures.Settings.Onboarding, settings.Onboarding);
            Assert.Equal(3, settings.RewardedAdDayLimit.Ads);
            Assert.Equal(EconomyFixtures.Settings.Products.GoldPacks, settings.Products.GoldPacks);
            Assert.Equal(EconomyFixtures.Settings.Products.Starter, settings.Products.Starter);
            Assert.Equal(EconomyFixtures.Usd(499), settings.Products.RemoveAds);
            Assert.Equal(8, settings.Products.SkinsForGold);
            Assert.Equal(
                ("campaign-jam.odds.csv", 2, 12, "economy.profiles.json"),
                (file.Data.Campaign, file.Data.Greybox.Count, file.Data.FirstCoupleLevel.Value, file.Data.Profiles));
            Assert.Equal((1000, 365, 500, 90), (file.BaseRun.PlayersPerProfile, file.BaseRun.Days, file.SweepRun.PlayersPerProfile, file.SweepRun.Days));
            Assert.Equal(file.BaseRun.Seed, file.SweepRun.Seed);
        }

        [Fact]
        public void The_committed_profiles_are_on_the_bots_basis_and_their_shares_make_the_whole()
        {
            ReadOnlyArray<PlayerProfile> profiles = Assert.IsType<EconomyReadResult<ReadOnlyArray<PlayerProfile>>.Read>(EconomyJson.ReadProfiles(ProfilesText)).Value;

            Assert.Equal(new[] { "casual", "regular", "binge", "payer" }, profiles.Select(profile => profile.Name));
            Assert.All(profiles, profile => Assert.Equal(SkillBasis.Bots, profile.Skill.Basis));
            Assert.Equal(1000, profiles.Sum(profile => profile.Share.Value));
            Assert.Equal(new[] { Purchasing.None, Purchasing.None, Purchasing.None, Purchasing.Payer }, profiles.Select(profile => profile.Spending.Purchasing));
        }

        [Theory]
        [InlineData("\"rewardedAdDayLimit\": 3", "\"rewardedAdDayLimit\": 0", "$.rewardedAdDayLimit")]
        [InlineData("\"format\": \"pc-econ-settings\"", "\"format\": \"pc-econ-profiles\"", "$.format")]
        [InlineData("\"formatVersion\": 1", "\"formatVersion\": 2", "$.formatVersion")]
        [InlineData("\"seed\": \"20261130\"", "\"seed\": \"-1\"", "$.run.seed")]
        [InlineData("\"spare\": 150", "\"spare\": 150, \"hint\": 50", "$.prices.hint")]
        [InlineData("\"max\": 5, ", "", "$.lives.max")]
        [InlineData("\"refillMinutes\": 30", "\"refillMinutes\": 0", "$.lives.refillMinutes")]
        [InlineData("{ \"days\": 30, \"gold\": 300 }", "{ \"days\": 3, \"gold\": 300 }", "$.rewards.streak")]
        [InlineData("\"currency\": \"USD\"", "\"currency\": \"usd\"", "$.products.currency")]
        [InlineData("\"product\": \"gold-pack-2\"", "\"product\": \"gold-pack-1\"", "$.products.goldPacks")]
        [InlineData("\"profiles\": \"economy.profiles.json\"", "\"profiles\": \"../economy.profiles.json\"", "$.data.profiles")]
        [InlineData("\"whenTaught\": 3", "\"whenTaught\": 4", "$.insight.whenTaught")]
        [InlineData("\"freeSparesTo\": 11", "\"freeSparesTo\": 4", "$.onboarding.freeSparesTo")]
        [InlineData("\"playersPerProfile\": 1000,", "\"playersPerProfile\": 5000,", "$.run.playersPerProfile")]
        [InlineData("\"sweepDays\": 90,", "\"sweepDays\": 3000,", "$.run.sweepPlayersPerProfile")]
        public void A_settings_mistake_is_reported_at_its_path(string committed, string changed, string path)
        {
            Assert.Contains(committed, SettingsText, StringComparison.Ordinal);

            var invalid = Assert.IsType<EconomyReadResult<EconomySettingsFile>.Invalid>(EconomyJson.ReadSettings(SettingsText.Replace(committed, changed, StringComparison.Ordinal)));

            Assert.Contains(invalid.Problems, problem => problem.Path == path);
        }

        [Theory]
        [InlineData("\"share\": 450", "\"share\": 1001", "$.profiles[0].share")]
        [InlineData("\"basis\": \"bots\"", "\"basis\": \"guess\"", "$.profiles[0].skill.basis")]
        [InlineData("\"sessionsPerDay\": [ 400, 400, 200 ]", "\"sessionsPerDay\": [ 400, 400 ]", "$.profiles[0].play.sessionsPerDay")]
        [InlineData("\"threeStars\": 43, \"twoStars\": 331", "\"threeStars\": 943, \"twoStars\": 331", "$.profiles[0].skill.plain.twoStars")]
        [InlineData("\"purchasing\": \"none\" }", "\"purchasing\": \"none\", \"starter\": 500 }", "$.profiles[0].spending.starter")]
        [InlineData("\"purchasing\": \"payer\",", "\"purchasing\": \"sometimes\",", "$.profiles[3].spending.purchasing")]
        [InlineData("\"dailyTries\": 3, \"lifeAd\": 500", "\"dailyTries\": 0, \"lifeAd\": 500", "$.profiles[0].meta.dailyTries")]
        [InlineData("\"plainAttemptSeconds\": 75", "\"plainAttemptSeconds\": 0", "$.profiles[0].play.plainAttemptSeconds")]
        public void A_profile_mistake_is_reported_at_its_path(string committed, string changed, string path)
        {
            Assert.Contains(committed, ProfilesText, StringComparison.Ordinal);

            int first = ProfilesText.IndexOf(committed, StringComparison.Ordinal);
            string text = string.Concat(ProfilesText.AsSpan(0, first), changed, ProfilesText.AsSpan(first + committed.Length));
            var invalid = Assert.IsType<EconomyReadResult<ReadOnlyArray<PlayerProfile>>.Invalid>(EconomyJson.ReadProfiles(text));

            Assert.Contains(invalid.Problems, problem => problem.Path == path);
        }

        [Theory]
        [InlineData("not json")]
        [InlineData("[]")]
        [InlineData("{ \"format\": \"pc-econ-profiles\", \"formatVersion\": 1, \"profiles\": [] }")]
        public void A_file_that_is_no_profiles_file_is_refused(string text)
        {
            Assert.IsType<EconomyReadResult<ReadOnlyArray<PlayerProfile>>.Invalid>(EconomyJson.ReadProfiles(text));
        }

        [Fact]
        public void A_profiles_file_holds_at_most_eight_profiles()
        {
            // The committed file's four profiles, three times over.
            const string Opening = "\"profiles\": [";
            int start = ProfilesText.IndexOf(Opening, StringComparison.Ordinal) + Opening.Length;
            int end = ProfilesText.LastIndexOf(']');
            string items = ProfilesText.Substring(start, end - start);
            string twelve = ProfilesText.Insert(end, "," + items + "," + items);

            var invalid = Assert.IsType<EconomyReadResult<ReadOnlyArray<PlayerProfile>>.Invalid>(EconomyJson.ReadProfiles(twelve));

            Assert.Contains(invalid.Problems, problem => problem.Path == "$.profiles" && problem.Message == "expected one to eight profiles");
        }

        [Fact]
        public void A_non_payer_has_no_spending_figures()
        {
            ReadOnlyArray<PlayerProfile> profiles = ((EconomyReadResult<ReadOnlyArray<PlayerProfile>>.Read)EconomyJson.ReadProfiles(ProfilesText)).Value;

            Assert.Equal(Spending.NeverBuys, profiles[0].Spending);
        }
    }
}
