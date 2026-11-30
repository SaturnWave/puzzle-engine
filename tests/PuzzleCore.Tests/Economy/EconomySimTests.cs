using System;
using System.IO;
using System.Linq;
using System.Text;
using PuzzleClient;
using PuzzleCore.Randomness;
using PuzzleCore.Search;
using PuzzleCore.Tests.Support;
using PuzzleEconomy;
using PuzzleMeta;
using SharedClient;
using Xunit;
using static PuzzleCore.Tests.Economy.EconomyFixtures;

namespace PuzzleCore.Tests.Economy
{
    /// <summary>
    /// The economy simulator as a whole: the committed data, determinism over workers and seeds, the gold's books, the
    /// derivation's rules on a case worked by hand, and the econ command.
    /// </summary>
    public sealed class EconomySimTests
    {
        private static readonly string CommittedSettings = RepositoryLayout.FullPath("packs/jam/economy/economy.settings.json");

        private static readonly Lazy<EconomyLoadResult.Loaded> Committed = new(() => Assert.IsType<EconomyLoadResult.Loaded>(EconomyFiles.Load(CommittedSettings)));

        [Fact]
        public void The_committed_economy_loads_with_its_profiles_copying_their_bots_on_the_greybox_couples()
        {
            EconomyInputs inputs = Committed.Value.Inputs;

            Assert.True(inputs.SkillIsProvisional);
            Assert.Equal(1083, inputs.Campaign.Levels.Count);
            foreach (PlayerProfile profile in inputs.Profiles)
            {
                GreyboxSkill bot = GreyboxSkill.Of(inputs.GreyboxForms, new LevelNumber(12), profile.Skill.Bot);
                Assert.Equal((bot.Plain, bot.Covered), (profile.Skill.Plain, profile.Skill.Covered));
            }
        }

        [Fact]
        public void A_profile_on_the_bots_basis_whose_figures_are_not_its_bots_is_refused()
        {
            EconomyInputs inputs = Committed.Value.Inputs;
            PlayerProfile casual = inputs.Profiles[0];
            PlayerProfile changed = casual with { Skill = casual.Skill with { Plain = casual.Skill.Plain with { } } };
            var other = new KindSkill(
                firstWin: new PerMille(casual.Skill.Plain.FirstWin.Value + 1), retryWin: casual.Skill.Plain.RetryWin, threeStars: casual.Skill.Plain.ThreeStars,
                twoStars: casual.Skill.Plain.TwoStars, nearMiss: casual.Skill.Plain.NearMiss, rewindWinnable: casual.Skill.Plain.RewindWinnable);
            ReadOnlyArray<PlayerProfile> profiles = ReadOnlyArray.CopyOf(inputs.Profiles.Select((profile, index) => index == 0 ? changed with { Skill = changed.Skill with { Plain = other } } : profile));

            Assert.Throws<ArgumentException>(() => new EconomyInputs(inputs.Settings, profiles, inputs.Campaign, inputs.GreyboxForms, inputs.FirstCoupleLevel));

            // The same figures as testers' are taken as they are.
            ReadOnlyArray<PlayerProfile> measured = ReadOnlyArray.CopyOf(profiles.Select((profile, index) => index == 0 ? profile with { Skill = profile.Skill with { Basis = SkillBasis.Testers } } : profile));
            Assert.False(new EconomyInputs(inputs.Settings, measured, inputs.Campaign, inputs.GreyboxForms, inputs.FirstCoupleLevel).Profiles.All(profile => profile.Skill.Basis == SkillBasis.Bots));
        }

        [Fact]
        public void The_inputs_refuse_shares_off_the_whole_a_name_twice_and_a_payers_pack_the_shop_lacks()
        {
            OddsTable campaign = Campaign(30, 30, AlwaysWins);
            Spending payer = new Spending(Purchasing: Purchasing.Payer, Starter: new PerMille(0), TopUp: new PerMille(0), TopUpBelow: new Gold(0), PackIndex: 4, PurchasesPer30Days: 0, RemoveAds: new PerMille(0), RemoveAdsAfterInterstitials: 0);

            Assert.Throws<ArgumentException>(() => Inputs(campaign, WinningGreybox, null, Profile(WinningGreybox, share: 999)));
            Assert.Throws<ArgumentException>(() => Inputs(campaign, WinningGreybox, null, Profile(WinningGreybox, share: 500), Profile(WinningGreybox, share: 500)));
            Assert.Throws<ArgumentException>(() => Inputs(campaign, WinningGreybox, null, Profile(WinningGreybox, name: "Regular")));
            Assert.Throws<ArgumentException>(() => Inputs(campaign, WinningGreybox, null, Profile(WinningGreybox, spending: payer)));
            Assert.Throws<ArgumentException>(() => Inputs(campaign, WinningGreybox, null, NineProfiles()));
        }

        [Fact]
        public void A_run_keeps_at_most_a_million_player_days_a_profile()
        {
            Assert.Equal(1_000_000, new EconomyRun(playersPerProfile: 1000, days: 1000, TestSeed, FirstDay, workers: 1).PlayersPerProfile * 1000);
            Assert.Throws<ArgumentOutOfRangeException>(() => new EconomyRun(playersPerProfile: 1001, days: 1000, TestSeed, FirstDay, workers: 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => new EconomyRun(playersPerProfile: 1000, days: 1000, TestSeed, FirstDay, workers: 1).Sized(playersPerProfile: 2000, days: 501));
        }

        [Fact]
        public void One_worker_and_four_and_a_second_run_give_the_same_economy_and_another_seed_another()
        {
            EconomyInputs inputs = Committed.Value.Inputs;
            var run = new EconomyRun(playersPerProfile: 3, days: 15, seed: new Seed(11), firstDay: new UtcDay(20454), workers: 1);

            EconomyResult once = EconomySim.Run(inputs, run);
            EconomyResult again = EconomySim.Run(inputs, run.WithWorkers(4));
            EconomyResult reseeded = EconomySim.Run(inputs, new EconomyRun(playersPerProfile: 3, days: 15, seed: new Seed(12), firstDay: new UtcDay(20454), workers: 4));

            Assert.Equal(EconomyReport.BaseCsv(once), EconomyReport.BaseCsv(again));
            Assert.All(once.Profiles.Zip(again.Profiles), pair => Assert.Equal(pair.First.GoldEarnedByActiveDay, pair.Second.GoldEarnedByActiveDay));
            Assert.NotEqual(EconomyReport.BaseCsv(once), EconomyReport.BaseCsv(reseeded));
        }

        [Fact]
        public void The_gold_held_at_the_end_is_what_was_earned_and_bought_less_what_was_spent()
        {
            EconomyResult result = EconomySim.Run(Committed.Value.Inputs, new EconomyRun(playersPerProfile: 4, days: 40, seed: new Seed(5), firstDay: new UtcDay(20454), workers: 4));

            foreach (ProfileResult profile in result.Profiles)
            {
                long earned = new[]
                {
                    Metric.GoldFromPlainWins, Metric.GoldFromCoveredWins, Metric.GoldFromStars, Metric.GoldFromDaily, Metric.GoldFromStreak,
                    Metric.GoldFromStarterPack, Metric.GoldFromPacks,
                }.Sum(profile.Total);
                long spent = new[] { Metric.GoldOnSpares, Metric.GoldOnRewinds, Metric.GoldOnSkins }.Sum(profile.Total);

                Assert.Equal(earned - spent, profile.Total(Metric.EndGold));
                Assert.Equal(profile.Total(Metric.FailScreenAds) + profile.Total(Metric.LifeAds), profile.Total(Metric.RewardedAds));
                Assert.True(profile.Total(Metric.RewardedAds) <= 5 * profile.Total(Metric.ActiveDays));
                Assert.Equal(profile.Total(Metric.ActiveDays), profile.GoldEarnedByActiveDay.Count);
                Assert.Equal(profile.Total(Metric.GoldFromPlainWins) + profile.Total(Metric.GoldFromCoveredWins) + profile.Total(Metric.GoldFromStars)
                    + profile.Total(Metric.GoldFromDaily) + profile.Total(Metric.GoldFromStreak), profile.GoldEarnedByActiveDay.Sum());
            }
        }

        [Fact]
        public void The_derivation_applies_its_rules_to_a_case_worked_by_hand()
        {
            // A regular player wins ten plain levels a day at three stars: 250 gold a day, with no fail, ad, peek or rescue.
            EconomyInputs inputs = Inputs(Campaign(400, 400, AlwaysWins), WinningGreybox, null, Profile(WinningGreybox));
            var run = new EconomyRun(playersPerProfile: 2, days: 5, seed: TestSeed, firstDay: FirstDay, workers: 4);

            Derivation derivation = EconomyDerivation.Run(inputs, run, run.Sized(playersPerProfile: 2, days: 3));
            string Value(string name) => derivation.Numbers.Single(number => number.Name == name).Value;

            Assert.Equal("250 a campaign day for the population mix (250 over all active days)", Value("gold per UTC day"));
            Assert.Equal("1", Value("rewarded-ad day limit N"));
            Assert.Equal("5 lives, one back every 30 minutes", Value("lives: maximum and refill"));
            Assert.Equal("3 when taught, +1 per 3 covered wins, +1 per daily solved, at most 3", Value("Insight charges"));
            Assert.Equal(
                "$1.99 = 600 (2.40 campaign days of the regular's earned gold); $4.99 = 1700 (6.80 campaign days of the regular's earned gold); "
                + "$9.99 = 3600 (14.40 campaign days of the regular's earned gold); $19.99 = 7800 (31.20 campaign days of the regular's earned gold)",
                Value("gold packs"));
            Assert.Equal("1200 gold and its own skin, for $1.99", Value("starter pack"));
            Assert.Equal("3500 gold", Value("skin price"));
            Assert.Equal(new[] { 6, 30, 24 }, derivation.Sweeps.Select(sweep => sweep.Rows.Count));
            Assert.All(derivation.Sweeps.SelectMany(sweep => sweep.Rows), row => Assert.True(row.Passes));
        }

        [Fact]
        public void The_lives_test_and_the_binding_caps_count_campaign_days_not_the_days_after_the_campaign()
        {
            // Day 0: levels 1-20 won, levels 21-25 each lose a life on a first attempt and win the retry; the fifth fail shows
            // no screen (4 a session); level 26 meets no life and the day ends blocked. Day 1 wins level 26, the last. Days 2-9
            // play nothing more. One blocked day in two campaign days: 500‰, against 100‰ of the ten active days.
            EconomyInputs inputs = Inputs(Campaign(26, 20, Runs()), WinningGreybox, null, Profile(WinningGreybox, play: Habits(attempts: 40), estimates: RetriesWin));
            var run = new EconomyRun(playersPerProfile: 1, days: 10, seed: TestSeed, firstDay: FirstDay, workers: 1);

            Derivation derivation = EconomyDerivation.Run(inputs, run, run);
            SweepRow startingLives = derivation.Sweeps[1].Rows.Single(row => row.Variant == "5 lives, 30 min");

            Assert.False(startingLives.Passes);
            Assert.StartsWith("blocked campaign days 500‰ (regular 500‰)", startingLives.Figures, StringComparison.Ordinal);
            Assert.Equal("6 lives, one back every 30 minutes", derivation.Numbers.Single(number => number.Name == "lives: maximum and refill").Value);
            Assert.Contains(
                "4 fail screens a game session (held back per campaign day: regular 0.50)",
                derivation.Numbers.Single(number => number.Name == "caps that bind").Value,
                StringComparison.Ordinal);
        }

        [Fact]
        public void The_lives_test_also_holds_each_profile_to_its_own_limit()
        {
            // The regular profile, nine tenths of the players, plays two levels a session and is never blocked; the binge
            // profile is blocked on one of its two campaign days (500‰). The mix's 50‰ passes, the binge profile's does not.
            EconomyInputs inputs = Inputs(
                Campaign(26, 20, Runs()),
                WinningGreybox,
                null,
                Profile(WinningGreybox, share: 900, play: Habits(attempts: 4), estimates: RetriesWin),
                Profile(WinningGreybox, name: "binge", share: 100, play: Habits(attempts: 40), estimates: RetriesWin));
            var run = new EconomyRun(playersPerProfile: 1, days: 10, seed: TestSeed, firstDay: FirstDay, workers: 1);

            Derivation derivation = EconomyDerivation.Run(inputs, run, run);
            SweepRow startingLives = derivation.Sweeps[1].Rows.Single(row => row.Variant == "5 lives, 30 min");

            Assert.StartsWith("blocked campaign days 50‰ (regular 0‰, binge 500‰)", startingLives.Figures, StringComparison.Ordinal);
            Assert.False(startingLives.Passes);
        }

        [Fact]
        public void The_packs_and_the_starter_pack_follow_the_spares_price()
        {
            // With a spare at 200 the smallest pack holds 800, and the others keep their gold per dollar: 1,700 x 800 / 600
            // = 2,266, rounded down to 2,250; 4,800; 10,400. The starter pack: twice 800, under 7 days of 250 gold.
            EconomySettings dearSpares = Settings with { Prices = Settings.Prices with { Spare = new Gold(200) } };
            EconomyInputs inputs = Inputs(Campaign(400, 400, AlwaysWins), WinningGreybox, dearSpares, Profile(WinningGreybox));
            var run = new EconomyRun(playersPerProfile: 1, days: 3, seed: TestSeed, firstDay: FirstDay, workers: 1);

            Derivation derivation = EconomyDerivation.Run(inputs, run, run);
            string Value(string name) => derivation.Numbers.Single(number => number.Name == name).Value;

            Assert.Equal(
                "$1.99 = 800 (3.20 campaign days of the regular's earned gold); $4.99 = 2250 (9.00 campaign days of the regular's earned gold); "
                + "$9.99 = 4800 (19.20 campaign days of the regular's earned gold); $19.99 = 10400 (41.60 campaign days of the regular's earned gold)",
                Value("gold packs"));
            Assert.Equal("1600 gold and its own skin, for $1.99", Value("starter pack"));
        }

        [Theory]
        [InlineData(4, 3, "700 gold and its own skin, for $1.99", "1400 gold")]
        [InlineData(1, 1, "600 gold and its own skin, for $1.99", "250 gold")]
        public void The_starter_pack_keeps_to_a_week_of_gold_and_its_floor_and_a_skin_to_its_floor(int levelsADay, int stars, string starter, string skin)
        {
            // Four three-star wins a day earn 100 gold: a week's 700 is under twice the smallest pack's 600, and a skin is 14
            // days' 1,400. One one-star win a day earns 15: a week's 105 is under the starter pack's floor of 600, and 14
            // days' 210, to the nearest 50, is under the skin's floor of 250.
            BotRuns runs = stars == 3 ? AlwaysWins : Runs(oneStar: 200);
            EconomyInputs inputs = Inputs(Table(400, _ => LevelKind.Plan, _ => runs), WinningGreybox, null, Profile(WinningGreybox, play: Habits(attempts: levelsADay)));
            var run = new EconomyRun(playersPerProfile: 1, days: 3, TestSeed, FirstDay, workers: 1);

            Derivation derivation = EconomyDerivation.Run(inputs, run, run);
            string Value(string name) => derivation.Numbers.Single(number => number.Name == name).Value;

            Assert.Equal(starter, Value("starter pack"));
            Assert.Equal(skin, Value("skin price"));
        }

        [Fact]
        public void The_sweeps_always_try_the_starting_values_even_off_their_grids()
        {
            // 10 lives, one back every 25 minutes, and at most 5 charges are off the sweeps' grids. Every variant passes, so
            // the starting values, simulated with the rest, are the ones chosen.
            EconomySettings offGrid = Settings with
            {
                Lives = new LivesRules(max: 10, refill: Duration.FromMinutes(25), startWhenWon: new LevelNumber(20), lifeAdsPerDay: 3),
                Insight = new InsightRules(whenTaught: 3, coveredWinsPerCharge: 3, perDailySolved: 1, max: 5, taughtAtLevel: new LevelNumber(27)),
            };
            EconomyInputs inputs = Inputs(Campaign(400, 400, AlwaysWins), WinningGreybox, offGrid, Profile(WinningGreybox));
            var run = new EconomyRun(playersPerProfile: 1, days: 2, TestSeed, FirstDay, workers: 1);

            Derivation derivation = EconomyDerivation.Run(inputs, run, run);
            string Value(string name) => derivation.Numbers.Single(number => number.Name == name).Value;

            Assert.Equal("10 lives, one back every 25 minutes", Value("lives: maximum and refill"));
            Assert.Equal("3 when taught, +1 per 3 covered wins, +1 per daily solved, at most 5", Value("Insight charges"));
            Assert.Equal(new[] { 6, 7 * 6, 4 * 4 * 2 }, derivation.Sweeps.Select(sweep => sweep.Rows.Count));
            Assert.Contains(derivation.Sweeps[1].Rows, row => row.Variant == "10 lives, 25 min");
        }

        [Fact]
        public void The_mix_weights_each_profile_by_its_share_and_a_rank_is_the_nearest_rank()
        {
            var light = new PlayerTally();
            var heavy = new PlayerTally();
            light.Add(Metric.ActiveDays, 4);
            light.Add(Metric.Interstitials, 4);
            heavy.Add(Metric.ActiveDays, 4);
            heavy.Add(Metric.Interstitials, 8);
            foreach (int gold in new[] { 40, 10, 30, 20 })
            {
                light.RecordActiveDay(gold, campaignDay: true);
            }

            PlayerProfile profile = Profile(WinningGreybox);
            var lights = new ProfileResult(profile with { Name = "light", Share = new PerMille(250) }, new[] { light });
            var heavies = new ProfileResult(profile with { Name = "heavy", Share = new PerMille(750) }, new[] { heavy });
            var result = new EconomyResult(Settings, new EconomyRun(playersPerProfile: 1, days: 4, seed: TestSeed, firstDay: FirstDay, workers: 1), ReadOnlyArray.Of(lights, heavies));

            // 1 an active day for a quarter of the players and 2 for the rest: 1.75.
            Assert.Equal(1750, result.MixPerActiveDayThousandths(Metric.Interstitials));
            Assert.Equal(new[] { 10, 20, 30, 40 }, lights.GoldEarnedByActiveDay);
            Assert.Equal(
                (10, 10, 20, 30, 40),
                (lights.GoldEarnedAtRank(0), lights.GoldEarnedAtRank(250), lights.GoldEarnedAtRank(500), lights.GoldEarnedAtRank(510), lights.GoldEarnedAtRank(1000)));
        }

        [Fact]
        public void The_derivation_needs_the_reference_profile()
        {
            EconomyInputs inputs = Inputs(Campaign(30, 30, AlwaysWins), WinningGreybox, null, Profile(WinningGreybox, name: "casual"));
            var run = new EconomyRun(playersPerProfile: 1, days: 1, seed: TestSeed, firstDay: FirstDay, workers: 1);

            Assert.Throws<ArgumentException>(() => EconomyDerivation.Run(inputs, run, run));
        }

        [Fact]
        public void The_econ_command_reports_the_derived_numbers_and_writes_its_files()
        {
            string folder = CopyOfCommittedEconomy(playersPerProfile: 2, days: 6, sweepPlayers: 1, sweepDays: 3);
            try
            {
                string output = Path.Combine(folder, "out");
                CliResult result = CliProcess.Run("econ", Path.Combine(folder, "economy.settings.json"), output);

                Assert.Equal(0, result.ExitCode);
                Assert.Contains("derived numbers (provisional: the skill is the bots' until P13's tester data replaces it):\n", result.Output, StringComparison.Ordinal);
                Assert.Contains("  rewarded-ad day limit N: ", result.Output, StringComparison.Ordinal);
                Assert.StartsWith("simulated in ", result.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries).Last(), StringComparison.Ordinal);
                Assert.StartsWith(EconomyReport.BaseHeader + "\ncasual,active_days,", File.ReadAllText(Path.Combine(output, "economy.base.csv"), Encoding.UTF8), StringComparison.Ordinal);
                Assert.StartsWith("profiles (share, bot, basis):\n", File.ReadAllText(Path.Combine(output, "economy.report.txt"), Encoding.UTF8), StringComparison.Ordinal);
            }
            finally
            {
                Directory.Delete(folder, recursive: true);
            }
        }

        [Fact]
        public void The_econ_command_refuses_bad_arguments_and_files_that_do_not_load_naming_them()
        {
            string missing = Path.Combine(Path.GetTempPath(), "puzzle-econ-" + Guid.NewGuid().ToString("N"), "economy.settings.json");
            string folder = CopyOfCommittedEconomy(playersPerProfile: 1, days: 1, sweepPlayers: 1, sweepDays: 1);
            try
            {
                File.WriteAllText(Path.Combine(folder, "economy.profiles.json"), "{ }");
                CliResult usage = CliProcess.Run("econ");
                CliResult absent = CliProcess.Run("econ", missing);
                CliResult broken = CliProcess.Run("econ", Path.Combine(folder, "economy.settings.json"));

                Assert.Equal(2, usage.ExitCode);
                Assert.Contains("PuzzleCore.Cli econ <settings.json> [outDir]", usage.Output, StringComparison.Ordinal);
                Assert.Equal(2, absent.ExitCode);
                Assert.StartsWith(missing + ": cannot be read: ", absent.Output, StringComparison.Ordinal);
                Assert.Equal(2, broken.ExitCode);
                Assert.Contains(Path.Combine(folder, "economy.profiles.json") + ": $.format: missing field", broken.Output, StringComparison.Ordinal);
            }
            finally
            {
                Directory.Delete(folder, recursive: true);
            }
        }

        [Fact]
        public void The_econ_command_refuses_profiles_without_the_regular_profile()
        {
            string folder = CopyOfCommittedEconomy(playersPerProfile: 1, days: 1, sweepPlayers: 1, sweepDays: 1);
            try
            {
                string profiles = Path.Combine(folder, "economy.profiles.json");
                File.WriteAllText(profiles, OnlyOnce(File.ReadAllText(profiles, Encoding.UTF8), "\"name\": \"regular\"", "\"name\": \"steady\""), new UTF8Encoding(false));
                string settings = Path.Combine(folder, "economy.settings.json");
                CliResult result = CliProcess.Run("econ", settings);

                Assert.Equal(2, result.ExitCode);
                Assert.StartsWith(settings + ": the profiles have no profile named regular, whose figures the derivation reads\n", result.Output, StringComparison.Ordinal);
            }
            finally
            {
                Directory.Delete(folder, recursive: true);
            }
        }

        /// <summary>Nine profiles of the bot's figures, one more than a simulation holds.</summary>
        private static PlayerProfile[] NineProfiles() =>
            Enumerable.Range(1, 9).Select(index => Profile(WinningGreybox, name: "p" + Number(index), share: index == 9 ? 112 : 111)).ToArray();

        /// <summary>A temporary copy of packs/jam/economy whose settings ask for runs of the given sizes.</summary>
        private static string CopyOfCommittedEconomy(int playersPerProfile, int days, int sweepPlayers, int sweepDays)
        {
            string folder = Path.Combine(Path.GetTempPath(), "puzzle-econ-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            foreach (string file in Directory.GetFiles(RepositoryLayout.FullPath("packs/jam/economy")))
            {
                File.Copy(file, Path.Combine(folder, Path.GetFileName(file)));
            }

            string settings = Path.Combine(folder, "economy.settings.json");
            string text = File.ReadAllText(settings, Encoding.UTF8);
            text = OnlyOnce(text, "\"playersPerProfile\": 1000,", "\"playersPerProfile\": " + Number(playersPerProfile) + ",");
            text = OnlyOnce(text, "\"days\": 365,\n    \"sweepPlayersPerProfile\": 500,", "\"days\": " + Number(days) + ",\n    \"sweepPlayersPerProfile\": " + Number(sweepPlayers) + ",");
            text = OnlyOnce(text, "\"sweepDays\": 90,", "\"sweepDays\": " + Number(sweepDays) + ",");
            File.WriteAllText(settings, text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            return folder;
        }

        /// <summary>The text with its one occurrence of <paramref name="found"/> replaced; a committed file without exactly one is a broken test.</summary>
        private static string OnlyOnce(string text, string found, string replacement)
        {
            int first = text.IndexOf(found, StringComparison.Ordinal);
            if (first < 0 || text.IndexOf(found, first + 1, StringComparison.Ordinal) >= 0)
            {
                throw new InvalidOperationException("The committed settings hold " + found + " other than once.");
            }

            return string.Concat(text.AsSpan(0, first), replacement, text.AsSpan(first + found.Length));
        }

        private static string Number(int value) => value.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }
}
