using System;
using System.Collections.Generic;
using System.Linq;
using PuzzleClient;
using PuzzleCore;
using PuzzleCore.Json;
using PuzzleCore.Randomness;
using PuzzleMeta;
using SharedClient;

namespace PuzzleEconomy
{
    /// <summary>Where an economy settings file finds its data, by paths relative to its own folder.</summary>
    public sealed record EconomyDataFiles(string Campaign, ReadOnlyArray<string> Greybox, LevelNumber FirstCoupleLevel, string Profiles);

    /// <summary>
    /// An economy settings file: its numbers, its data files, and the runs it asks for, each on one worker until the caller
    /// says: the base run, and the smaller run each sweep variant gets.
    /// </summary>
    public sealed record EconomySettingsFile(EconomySettings Settings, EconomyDataFiles Data, EconomyRun BaseRun, EconomyRun SweepRun);

    /// <summary>What reading an economy file gave: its value, or every problem found, each with its JSON path. Closed set.</summary>
    public abstract record EconomyReadResult<T>
    {
        private EconomyReadResult()
        {
        }

        public sealed record Read(T Value) : EconomyReadResult<T>;

        public sealed record Invalid(ReadOnlyArray<FileProblem> Problems) : EconomyReadResult<T>;
    }

    /// <summary>
    /// The economy simulator's two files, written by hand and read strictly like the content plan (LotPlanJson): unknown
    /// fields, missing fields, values out of range and the mistakes each type refuses are reported with their JSON paths;
    /// the readers never throw. Per-mille figures are 0-1000, gold and prices whole numbers (prices in minor units),
    /// durations in whole seconds or minutes as named.
    /// <para>pc-econ-settings (one file per simulated economy):</para>
    /// <code>
    /// { "format": "pc-econ-settings", "formatVersion": 1,
    ///   "data": { "campaign": "campaign-jam.odds.csv", "greybox": [ "greybox-jam-1-a.odds.csv" ], "firstCoupleLevel": 12,
    ///             "profiles": "economy.profiles.json" },
    ///   "run": { "playersPerProfile": 1000, "days": 365, "sweepPlayersPerProfile": 500, "sweepDays": 120, "seed": "1", "firstUtcDay": 20454 },
    ///   "rewards": { "plainWin": 10, "coveredWin": 20, "perStar": 5, "dailyLot": 30, "streak": [ { "days": 7, "gold": 100 } ] },
    ///   "prices": { "spare": 150, "rewind": 50, "skin": 1000 },
    ///   "lives": { "max": 5, "refillMinutes": 30, "startWhenWon": 20, "lifeAdsPerDay": 3 },
    ///   "insight": { "whenTaught": 3, "coveredWinsPerCharge": 3, "perDailySolved": 1, "max": 3, "taughtAtLevel": 27 },
    ///   "onboarding": { "failOfferFrom": 12, "freeSparesFrom": 5, "freeSparesTo": 11, "freeSpares": 2, "endsWhenWon": 20, "dailyOpensWhenWon": 20 },
    ///   "rewardedAdDayLimit": 3,
    ///   "products": { "currency": "USD", "goldPacks": [ { "product": "gold-pack-1", "gold": 600, "price": 199 } ],
    ///                 "starterPack": { "gold": 600, "price": 199 }, "removeAds": 499, "skinsForGold": 8 } }
    /// </code>
    /// <para>pc-econ-profiles (the player profiles, behavioural and provisional):</para>
    /// <code>
    /// { "format": "pc-econ-profiles", "formatVersion": 1, "profiles": [ {
    ///   "name": "regular", "share": 400,
    ///   "skill": { "basis": "bots", "bot": "Planner3",
    ///              "plain": { "firstWin": 870, "retryWin": 870, "threeStars": 50, "twoStars": 500, "nearMiss": 830, "rewindWinnable": 900 },
    ///              "covered": { ... the same fields ... } },
    ///   "estimates": { "winAfterSpare": 900, "winAfterRewind": 700, "retryWinFloor": 100, "failLeftByPeek": 600 },
    ///   "play": { "activeDays": 800, "sessionsPerDay": [ 100, 400, 500 ], "attemptsPerSession": [ 0, 100, 200, 400, 300 ],
    ///             "quitAfterFail": 150, "plainAttemptSeconds": 70, "coveredAttemptSeconds": 110 },
    ///   "offers": { "ad": 500, "spare": 600, "rewind": 400 },
    ///   "meta": { "daily": 800, "dailyTries": 3, "lifeAd": 500, "peekOnRetry": 400, "skin": 300, "skinReserve": 300 },
    ///   "spending": { "purchasing": "payer", "starter": 500, "topUp": 300, "topUpBelow": 150, "pack": 0,
    ///                 "purchasesPer30Days": 2, "removeAds": 50, "removeAdsAfterInterstitials": 20 } } ] }
    /// </code>
    /// A non-payer's spending is { "purchasing": "none" } alone. The basis is "bots" or "testers".
    /// </summary>
    public static class EconomyJson
    {
        public const string SettingsFormat = "pc-econ-settings";
        public const string ProfilesFormat = "pc-econ-profiles";
        public const int FormatVersion = 1;

        private const int MaxGold = 1_000_000;
        private const long MaxMinorUnits = 100_000_000;
        private const int MaxCount = 10_000;
        private const int MaxLevel = 100_000;
        private const int MaxPlayers = 1_000_000;
        private const int MaxDays = 3_650;
        private const int MaxUtcDay = 1_000_000;
        private const int MaxWeights = 64;
        private const int MaxSeconds = 86_400;
        private const int MaxFiles = 16;

        public static EconomyReadResult<EconomySettingsFile> ReadSettings(string text)
        {
            var problems = new List<FileProblem>();
            JsonFields? root = Root(text, SettingsFormat, problems);
            if (root is null)
            {
                return Invalid<EconomySettingsFile>(problems);
            }

            EconomyDataFiles? data = Data(root.RequiredObject("data"), problems);
            (EconomyRun Base, EconomyRun Sweep)? runs = Runs(root.RequiredObject("run"));
            GoldRewards? rewards = Rewards(root.RequiredObject("rewards"), problems);
            GoldPrices? prices = Prices(root.RequiredObject("prices"));
            LivesRules? lives = Lives(root.RequiredObject("lives"));
            InsightRules? insight = Insight(root.RequiredObject("insight"));
            OnboardingRules? onboarding = Onboarding(root.RequiredObject("onboarding"));
            long? limit = root.RequiredInteger("rewardedAdDayLimit", 1, MaxCount);
            Products? products = ProductsOf(root.RequiredObject("products"), problems);
            root.RejectUnknownFields();
            if (problems.Count > 0 || data is null || runs is null || rewards is null || prices is null || lives is null
                || insight is null || onboarding is null || limit is null || products is null)
            {
                return Invalid<EconomySettingsFile>(problems);
            }

            var settings = new EconomySettings(rewards, prices, lives, insight, onboarding, new RewardedAdDayLimit((int)limit.Value), products);
            return new EconomyReadResult<EconomySettingsFile>.Read(new EconomySettingsFile(settings, data, runs.Value.Base, runs.Value.Sweep));
        }

        public static EconomyReadResult<ReadOnlyArray<PlayerProfile>> ReadProfiles(string text)
        {
            var problems = new List<FileProblem>();
            JsonFields? root = Root(text, ProfilesFormat, problems);
            JsonArray? items = root?.RequiredArray("profiles");
            root?.RejectUnknownFields();
            if (root is null || items is null)
            {
                return Invalid<ReadOnlyArray<PlayerProfile>>(problems);
            }

            var profiles = new List<PlayerProfile>();
            for (int index = 0; index < items.Items.Count; index++)
            {
                PlayerProfile? profile = Profile(JsonFields.Of(items.Items[index], JsonPath.Index(root.PathOf("profiles"), index), problems), problems);
                if (profile is not null)
                {
                    profiles.Add(profile);
                }
            }

            if (items.Items.Count == 0 || items.Items.Count > EconomyInputs.MaxProfiles)
            {
                root.Report("profiles", "expected one to eight profiles");
            }

            return problems.Count > 0
                ? Invalid<ReadOnlyArray<PlayerProfile>>(problems)
                : new EconomyReadResult<ReadOnlyArray<PlayerProfile>>.Read(ReadOnlyArray.CopyOf(profiles));
        }

        /// <summary>The root object after checking its format and version; null after reporting why there is none.</summary>
        private static JsonFields? Root(string text, string format, List<FileProblem> problems)
        {
            if (!(JsonReader.Parse(text) is JsonParseResult.Parsed parsed))
            {
                problems.Add(new FileProblem(JsonPath.Root, "not valid JSON"));
                return null;
            }

            JsonFields? root = JsonFields.Of(parsed.Value, JsonPath.Root, problems);
            if (root is null)
            {
                return null;
            }

            string? found = root.RequiredString("format");
            if (found is not null && !string.Equals(found, format, StringComparison.Ordinal))
            {
                root.Report("format", "expected \"" + format + "\"");
            }

            root.RequiredInteger("formatVersion", FormatVersion, FormatVersion);
            return root;
        }

        private static EconomyDataFiles? Data(JsonFields? fields, List<FileProblem> problems)
        {
            if (fields is null)
            {
                return null;
            }

            string? campaign = FileName(fields, "campaign");
            JsonArray? greybox = fields.RequiredArray("greybox");
            long? firstCouple = fields.RequiredInteger("firstCoupleLevel", 1, MaxLevel);
            string? profiles = FileName(fields, "profiles");
            fields.RejectUnknownFields();
            var forms = new List<string>();
            if (greybox is not null)
            {
                for (int index = 0; index < greybox.Items.Count; index++)
                {
                    string path = JsonPath.Index(fields.PathOf("greybox"), index);
                    string? form = fields.AsString(greybox.Items[index], path);
                    if (form is not null && IsFileName(form))
                    {
                        forms.Add(form);
                    }
                    else if (form is not null)
                    {
                        problems.Add(new FileProblem(path, "expected a file name in the settings file's folder"));
                    }
                }

                if (greybox.Items.Count == 0 || greybox.Items.Count > MaxFiles)
                {
                    fields.Report("greybox", "expected 1-16 greybox forms");
                }
            }

            return campaign is null || profiles is null || firstCouple is null || forms.Count == 0
                ? null
                : new EconomyDataFiles(campaign, ReadOnlyArray.CopyOf(forms), new LevelNumber((int)firstCouple.Value), profiles);
        }

        /// <summary>The base run and the sweeps' run, which share the seed and the first UTC day.</summary>
        private static (EconomyRun Base, EconomyRun Sweep)? Runs(JsonFields? fields)
        {
            if (fields is null)
            {
                return null;
            }

            long? players = fields.RequiredInteger("playersPerProfile", 1, MaxPlayers);
            long? days = fields.RequiredInteger("days", 1, MaxDays);
            long? sweepPlayers = fields.RequiredInteger("sweepPlayersPerProfile", 1, MaxPlayers);
            long? sweepDays = fields.RequiredInteger("sweepDays", 1, MaxDays);
            string? seedText = fields.RequiredString("seed");
            long? firstDay = fields.RequiredInteger("firstUtcDay", 0, MaxUtcDay);
            fields.RejectUnknownFields();
            Option<Seed> seed = seedText is null ? Option.None<Seed>() : Seed.Parse(seedText);
            if (seedText is not null && !seed.HasValue)
            {
                fields.Report("seed", "expected a seed: a plain decimal 64-bit unsigned integer, as a string");
            }

            bool baseFits = FitsInMemory(fields, "playersPerProfile", players, days);
            bool sweepFits = FitsInMemory(fields, "sweepPlayersPerProfile", sweepPlayers, sweepDays);
            if (players is null || days is null || sweepPlayers is null || sweepDays is null || firstDay is null || !baseFits || !sweepFits
                || !seed.TryGet(out Seed found))
            {
                return null;
            }

            var baseRun = new EconomyRun(playersPerProfile: (int)players.Value, days: (int)days.Value, seed: found, firstDay: new UtcDay(firstDay.Value), workers: 1);
            return (baseRun, baseRun.Sized(playersPerProfile: (int)sweepPlayers.Value, days: (int)sweepDays.Value));
        }

        /// <summary>Whether a run's players a profile times its days stay within <see cref="EconomyRun.MaxPlayerDays"/>; reported at the players' field when not.</summary>
        private static bool FitsInMemory(JsonFields fields, string playersField, long? players, long? days)
        {
            if (players is null || days is null || players.Value * days.Value <= EconomyRun.MaxPlayerDays)
            {
                return true;
            }

            fields.Report(playersField, "expected at most 1000000 player-days a run: the players a profile times the days");
            return false;
        }

        private static GoldRewards? Rewards(JsonFields? fields, List<FileProblem> problems)
        {
            if (fields is null)
            {
                return null;
            }

            Gold? plain = GoldOf(fields, "plainWin");
            Gold? covered = GoldOf(fields, "coveredWin");
            Gold? perStar = GoldOf(fields, "perStar");
            Gold? daily = GoldOf(fields, "dailyLot");
            JsonArray? streak = fields.RequiredArray("streak");
            fields.RejectUnknownFields();
            var rewards = new List<StreakReward>();
            for (int index = 0; streak is not null && index < streak.Items.Count; index++)
            {
                JsonFields? reward = JsonFields.Of(streak.Items[index], JsonPath.Index(fields.PathOf("streak"), index), problems);
                long? days = reward?.RequiredInteger("days", 1, MaxDays);
                Gold? gold = reward is null ? null : GoldOf(reward, "gold");
                reward?.RejectUnknownFields();
                if (days is not null && gold is not null)
                {
                    rewards.Add(new StreakReward((int)days.Value, gold.Value));
                }
            }

            if (plain is null || covered is null || perStar is null || daily is null || streak is null || rewards.Count != streak.Items.Count)
            {
                return null;
            }

            return Built(fields, "streak", () => new GoldRewards(plainWin: plain.Value, coveredWin: covered.Value, perStar: perStar.Value, dailyLot: daily.Value, streak: ReadOnlyArray.CopyOf(rewards)));
        }

        private static GoldPrices? Prices(JsonFields? fields)
        {
            if (fields is null)
            {
                return null;
            }

            Gold? spare = GoldOf(fields, "spare");
            Gold? rewind = GoldOf(fields, "rewind");
            Gold? skin = GoldOf(fields, "skin");
            fields.RejectUnknownFields();
            return spare is null || rewind is null || skin is null ? null : new GoldPrices(Spare: spare.Value, Rewind: rewind.Value, Skin: skin.Value);
        }

        private static LivesRules? Lives(JsonFields? fields)
        {
            if (fields is null)
            {
                return null;
            }

            long? max = fields.RequiredInteger("max", 1, MaxCount);
            long? refill = fields.RequiredInteger("refillMinutes", 1, 24 * 60);
            LevelNumber? start = Level(fields, "startWhenWon");
            long? lifeAds = fields.RequiredInteger("lifeAdsPerDay", 0, MaxCount);
            fields.RejectUnknownFields();
            return max is null || refill is null || start is null || lifeAds is null
                ? null
                : new LivesRules(max: (int)max.Value, refill: Duration.FromMinutes((int)refill.Value), startWhenWon: start.Value, lifeAdsPerDay: (int)lifeAds.Value);
        }

        private static InsightRules? Insight(JsonFields? fields)
        {
            if (fields is null)
            {
                return null;
            }

            long? whenTaught = fields.RequiredInteger("whenTaught", 0, MaxCount);
            long? perWins = fields.RequiredInteger("coveredWinsPerCharge", 1, MaxCount);
            long? perDaily = fields.RequiredInteger("perDailySolved", 0, MaxCount);
            long? max = fields.RequiredInteger("max", 1, MaxCount);
            LevelNumber? taughtAt = Level(fields, "taughtAtLevel");
            fields.RejectUnknownFields();
            if (whenTaught is null || perWins is null || perDaily is null || max is null || taughtAt is null)
            {
                return null;
            }

            return Built(fields, "whenTaught", () => new InsightRules(whenTaught: (int)whenTaught.Value, coveredWinsPerCharge: (int)perWins.Value, perDailySolved: (int)perDaily.Value, max: (int)max.Value, taughtAtLevel: taughtAt.Value));
        }

        private static OnboardingRules? Onboarding(JsonFields? fields)
        {
            if (fields is null)
            {
                return null;
            }

            LevelNumber? failOffer = Level(fields, "failOfferFrom");
            LevelNumber? sparesFrom = Level(fields, "freeSparesFrom");
            LevelNumber? sparesTo = Level(fields, "freeSparesTo");
            long? spares = fields.RequiredInteger("freeSpares", 0, MaxCount);
            LevelNumber? ends = Level(fields, "endsWhenWon");
            LevelNumber? daily = Level(fields, "dailyOpensWhenWon");
            fields.RejectUnknownFields();
            if (failOffer is null || sparesFrom is null || sparesTo is null || spares is null || ends is null || daily is null)
            {
                return null;
            }

            return Built(fields, "freeSparesTo", () => new OnboardingRules(failOfferFrom: failOffer.Value, freeSparesFrom: sparesFrom.Value, freeSparesTo: sparesTo.Value, freeSpares: (int)spares.Value, endsWhenWon: ends.Value, dailyOpensWhenWon: daily.Value));
        }

        private static Products? ProductsOf(JsonFields? fields, List<FileProblem> problems)
        {
            if (fields is null)
            {
                return null;
            }

            string? currencyText = fields.RequiredString("currency");
            JsonArray? packs = fields.RequiredArray("goldPacks");
            JsonFields? starter = fields.RequiredObject("starterPack");
            long? removeAds = fields.RequiredInteger("removeAds", 1, MaxMinorUnits);
            long? skins = fields.RequiredInteger("skinsForGold", 0, MaxCount);
            fields.RejectUnknownFields();
            Option<CurrencyCode> currency = CurrencyOf(fields, currencyText);
            if (!currency.TryGet(out CurrencyCode code))
            {
                return null;
            }

            var goldPacks = new List<GoldPack>();
            for (int index = 0; packs is not null && index < packs.Items.Count; index++)
            {
                JsonFields? pack = JsonFields.Of(packs.Items[index], JsonPath.Index(fields.PathOf("goldPacks"), index), problems);
                string? product = pack?.RequiredString("product");
                Gold? gold = pack is null ? null : GoldOf(pack, "gold", minimum: 1);
                long? price = pack?.RequiredInteger("price", 1, MaxMinorUnits);
                pack?.RejectUnknownFields();
                if (pack is not null && product is not null && gold is not null && price is not null)
                {
                    GoldPack? built = Built(pack, "product", () => new GoldPack(new ProductId(product), gold.Value, new Money(code, price.Value)));
                    if (built is not null)
                    {
                        goldPacks.Add(built);
                    }
                }
            }

            Gold? starterGold = starter is null ? null : GoldOf(starter, "gold", minimum: 1);
            long? starterPrice = starter?.RequiredInteger("price", 1, MaxMinorUnits);
            starter?.RejectUnknownFields();
            if (packs is null || goldPacks.Count != packs.Items.Count || starterGold is null || starterPrice is null || removeAds is null || skins is null)
            {
                return null;
            }

            return Built(fields, "goldPacks", () => new Products(
                ReadOnlyArray.CopyOf(goldPacks),
                new StarterPack(starterGold.Value, new Money(code, starterPrice.Value)),
                new Money(code, removeAds.Value),
                (int)skins.Value));
        }

        private static PlayerProfile? Profile(JsonFields? fields, List<FileProblem> problems)
        {
            if (fields is null)
            {
                return null;
            }

            string? name = fields.RequiredString("name");
            PerMille? share = PerMilleOf(fields, "share");
            Skill? skill = SkillOf(fields.RequiredObject("skill"));
            Estimates? estimates = EstimatesOf(fields.RequiredObject("estimates"));
            PlayHabits? play = PlayOf(fields.RequiredObject("play"), problems);
            OfferTakeUp? offers = OffersOf(fields.RequiredObject("offers"));
            MetaHabits? meta = MetaOf(fields.RequiredObject("meta"));
            Spending? spending = SpendingOf(fields.RequiredObject("spending"));
            fields.RejectUnknownFields();
            return name is null || share is null || skill is null || estimates is null || play is null || offers is null || meta is null || spending is null
                ? null
                : new PlayerProfile(name, share.Value, skill, estimates, play, offers, meta, spending);
        }

        private static Skill? SkillOf(JsonFields? fields)
        {
            if (fields is null)
            {
                return null;
            }

            string? basisText = fields.RequiredString("basis");
            string? bot = fields.RequiredString("bot");
            KindSkill? plain = KindSkillOf(fields.RequiredObject("plain"));
            KindSkill? covered = KindSkillOf(fields.RequiredObject("covered"));
            fields.RejectUnknownFields();
            Option<SkillBasis> basis = basisText switch
            {
                null => Option.None<SkillBasis>(),
                "bots" => Option.Some(SkillBasis.Bots),
                "testers" => Option.Some(SkillBasis.Testers),
                _ => Option.None<SkillBasis>(),
            };
            if (basisText is not null && !basis.HasValue)
            {
                fields.Report("basis", "expected \"bots\" or \"testers\"");
            }

            if (bot is { Length: 0 })
            {
                fields.Report("bot", "expected a bot's name, as the odds files name it");
            }

            return !basis.TryGet(out SkillBasis found) || bot is null or { Length: 0 } || plain is null || covered is null
                ? null
                : new Skill(found, bot, plain, covered);
        }

        private static KindSkill? KindSkillOf(JsonFields? fields)
        {
            if (fields is null)
            {
                return null;
            }

            PerMille? firstWin = PerMilleOf(fields, "firstWin");
            PerMille? retryWin = PerMilleOf(fields, "retryWin");
            PerMille? three = PerMilleOf(fields, "threeStars");
            PerMille? two = PerMilleOf(fields, "twoStars");
            PerMille? nearMiss = PerMilleOf(fields, "nearMiss");
            PerMille? rewind = PerMilleOf(fields, "rewindWinnable");
            fields.RejectUnknownFields();
            if (firstWin is null || retryWin is null || three is null || two is null || nearMiss is null || rewind is null)
            {
                return null;
            }

            return Built(fields, "twoStars", () => new KindSkill(
                firstWin: firstWin.Value,
                retryWin: retryWin.Value,
                threeStars: three.Value,
                twoStars: two.Value,
                nearMiss: nearMiss.Value,
                rewindWinnable: rewind.Value));
        }

        private static Estimates? EstimatesOf(JsonFields? fields)
        {
            if (fields is null)
            {
                return null;
            }

            PerMille? spare = PerMilleOf(fields, "winAfterSpare");
            PerMille? rewind = PerMilleOf(fields, "winAfterRewind");
            PerMille? floor = PerMilleOf(fields, "retryWinFloor");
            PerMille? peek = PerMilleOf(fields, "failLeftByPeek");
            fields.RejectUnknownFields();
            return spare is null || rewind is null || floor is null || peek is null
                ? null
                : new Estimates(WinAfterSpare: spare.Value, WinAfterRewind: rewind.Value, RetryWinFloor: floor.Value, FailLeftByPeek: peek.Value);
        }

        private static PlayHabits? PlayOf(JsonFields? fields, List<FileProblem> problems)
        {
            if (fields is null)
            {
                return null;
            }

            PerMille? activeDays = PerMilleOf(fields, "activeDays");
            CountWeights? sessions = WeightsOf(fields, "sessionsPerDay", problems);
            CountWeights? attempts = WeightsOf(fields, "attemptsPerSession", problems);
            PerMille? quit = PerMilleOf(fields, "quitAfterFail");
            long? plainSeconds = fields.RequiredInteger("plainAttemptSeconds", 1, MaxSeconds);
            long? coveredSeconds = fields.RequiredInteger("coveredAttemptSeconds", 1, MaxSeconds);
            fields.RejectUnknownFields();
            return activeDays is null || sessions is null || attempts is null || quit is null || plainSeconds is null || coveredSeconds is null
                ? null
                : new PlayHabits(ActiveDays: activeDays.Value, SessionsPerDay: sessions, AttemptsPerSession: attempts, QuitAfterFail: quit.Value, PlainAttempt: new Duration(plainSeconds.Value), CoveredAttempt: new Duration(coveredSeconds.Value));
        }

        private static OfferTakeUp? OffersOf(JsonFields? fields)
        {
            if (fields is null)
            {
                return null;
            }

            PerMille? ad = PerMilleOf(fields, "ad");
            PerMille? spare = PerMilleOf(fields, "spare");
            PerMille? rewind = PerMilleOf(fields, "rewind");
            fields.RejectUnknownFields();
            return ad is null || spare is null || rewind is null ? null : new OfferTakeUp(Ad: ad.Value, Spare: spare.Value, Rewind: rewind.Value);
        }

        private static MetaHabits? MetaOf(JsonFields? fields)
        {
            if (fields is null)
            {
                return null;
            }

            PerMille? daily = PerMilleOf(fields, "daily");
            long? tries = fields.RequiredInteger("dailyTries", 1, MaxCount);
            PerMille? lifeAd = PerMilleOf(fields, "lifeAd");
            PerMille? peek = PerMilleOf(fields, "peekOnRetry");
            PerMille? skin = PerMilleOf(fields, "skin");
            Gold? reserve = GoldOf(fields, "skinReserve");
            fields.RejectUnknownFields();
            return daily is null || tries is null || lifeAd is null || peek is null || skin is null || reserve is null
                ? null
                : new MetaHabits(Daily: daily.Value, DailyTries: (int)tries.Value, LifeAd: lifeAd.Value, PeekOnRetry: peek.Value, Skin: skin.Value, SkinReserve: reserve.Value);
        }

        private static Spending? SpendingOf(JsonFields? fields)
        {
            if (fields is null)
            {
                return null;
            }

            string? purchasing = fields.RequiredString("purchasing");
            switch (purchasing)
            {
                case null:
                    fields.RejectUnknownFields();
                    return null;
                case "none":
                    fields.RejectUnknownFields();
                    return Spending.NeverBuys;
                case "payer":
                    PerMille? starter = PerMilleOf(fields, "starter");
                    PerMille? topUp = PerMilleOf(fields, "topUp");
                    Gold? below = GoldOf(fields, "topUpBelow");
                    long? pack = fields.RequiredInteger("pack", 0, MaxCount);
                    long? perMonth = fields.RequiredInteger("purchasesPer30Days", 0, MaxCount);
                    PerMille? removeAds = PerMilleOf(fields, "removeAds");
                    long? after = fields.RequiredInteger("removeAdsAfterInterstitials", 0, MaxCount);
                    fields.RejectUnknownFields();
                    return starter is null || topUp is null || below is null || pack is null || perMonth is null || removeAds is null || after is null
                        ? null
                        : new Spending(Purchasing: Purchasing.Payer, Starter: starter.Value, TopUp: topUp.Value, TopUpBelow: below.Value, PackIndex: (int)pack.Value, PurchasesPer30Days: (int)perMonth.Value, RemoveAds: removeAds.Value, RemoveAdsAfterInterstitials: (int)after.Value);
                default:
                    fields.Report("purchasing", "expected \"none\" or \"payer\"");
                    fields.RejectUnknownFields();
                    return null;
            }
        }

        private static CountWeights? WeightsOf(JsonFields fields, string name, List<FileProblem> problems)
        {
            JsonArray? array = fields.RequiredArray(name);
            if (array is null)
            {
                return null;
            }

            var weights = new List<int>();
            for (int index = 0; index < array.Items.Count; index++)
            {
                long? weight = fields.AsInteger(array.Items[index], JsonPath.Index(fields.PathOf(name), index), 0, PerMille.Whole);
                if (weight is not null)
                {
                    weights.Add((int)weight.Value);
                }
            }

            if (array.Items.Count == 0 || array.Items.Count > MaxWeights || weights.Count != array.Items.Count || weights.Sum() != PerMille.Whole)
            {
                problems.Add(new FileProblem(fields.PathOf(name), "expected 1-64 per-mille weights, for 1, 2, ..., that add up to 1000"));
                return null;
            }

            return new CountWeights(ReadOnlyArray.CopyOf(weights));
        }

        private static Option<CurrencyCode> CurrencyOf(JsonFields fields, string? text)
        {
            if (text is null)
            {
                return Option.None<CurrencyCode>();
            }

            try
            {
                return Option.Some(new CurrencyCode(text));
            }
            catch (ArgumentException problem)
            {
                fields.Report("currency", problem.Message);
                return Option.None<CurrencyCode>();
            }
        }

        private static string? FileName(JsonFields fields, string name)
        {
            string? file = fields.RequiredString(name);
            if (file is not null && !IsFileName(file))
            {
                fields.Report(name, "expected a file name in the settings file's folder");
                return null;
            }

            return file;
        }

        /// <summary>A file in the settings file's own folder: 1-128 characters, none a path separator, and not "." or "..".</summary>
        private static bool IsFileName(string text) =>
            text.Length > 0 && text.Length <= 128 && text != "." && text != ".."
            && !text.Contains('/', StringComparison.Ordinal) && !text.Contains('\\', StringComparison.Ordinal) && !text.Contains(':', StringComparison.Ordinal);

        private static LevelNumber? Level(JsonFields fields, string name)
        {
            long? value = fields.RequiredInteger(name, 1, MaxLevel);
            return value is null ? null : new LevelNumber((int)value.Value);
        }

        private static Gold? GoldOf(JsonFields fields, string name, int minimum = 0)
        {
            long? value = fields.RequiredInteger(name, minimum, MaxGold);
            return value is null ? null : new Gold((int)value.Value);
        }

        private static PerMille? PerMilleOf(JsonFields fields, string name)
        {
            long? value = fields.RequiredInteger(name, 0, PerMille.Whole);
            return value is null ? null : new PerMille((int)value.Value);
        }

        /// <summary>A value whose own type checks it; null after reporting the type's refusal on the named field.</summary>
        private static T? Built<T>(JsonFields fields, string name, Func<T> build)
            where T : class
        {
            try
            {
                return build();
            }
            catch (ArgumentException problem)
            {
                fields.Report(name, problem.Message);
                return default;
            }
        }

        private static EconomyReadResult<T> Invalid<T>(List<FileProblem> problems) =>
            new EconomyReadResult<T>.Invalid(ReadOnlyArray.CopyOf(problems));
    }
}
