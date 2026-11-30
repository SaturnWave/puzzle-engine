using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using PuzzleCore;
using PuzzleCore.Randomness;
using SharedClient;

namespace PuzzleEconomy
{
    /// <summary>
    /// The simulation's data: the economy's numbers, the player profiles, the campaign's odds and the greybox forms' odds,
    /// whose couples start at <see cref="FirstCoupleLevel"/>. It checks that they fit together and works out each profile's
    /// campaign chances once, so settings compared one against another (<see cref="With"/>) share them.
    /// </summary>
    public sealed class EconomyInputs
    {
        /// <summary>The most profiles a simulation holds, which bounds its memory with <see cref="EconomyRun.MaxPlayerDays"/>.</summary>
        public const int MaxProfiles = 8;

        private const int MaxProfileNameLength = 32;

        private readonly ReadOnlyArray<ReadOnlyArray<LevelChances>> _chances;

        public EconomyInputs(EconomySettings settings, ReadOnlyArray<PlayerProfile> profiles, OddsTable campaign, ReadOnlyArray<OddsTable> greyboxForms, LevelNumber firstCoupleLevel)
        {
            RequireFitting(settings, profiles);
            var chances = new List<ReadOnlyArray<LevelChances>>();
            foreach (PlayerProfile profile in profiles)
            {
                GreyboxSkill bot = GreyboxSkill.Of(greyboxForms, firstCoupleLevel, profile.Skill.Bot);
                bool copiesItsBot = profile.Skill.Plain == bot.Plain && profile.Skill.Covered == bot.Covered;
                if (profile.Skill.Basis == SkillBasis.Bots && !copiesItsBot)
                {
                    throw new ArgumentException(
                        "Profile " + profile.Name + " is on the bots' basis, so its greybox figures are its bot's, " + profile.Skill.Bot + "'s.", nameof(profiles));
                }

                chances.Add(CampaignChances.For(profile, campaign, bot));
            }

            Settings = settings;
            Profiles = profiles;
            Campaign = campaign;
            GreyboxForms = greyboxForms;
            FirstCoupleLevel = firstCoupleLevel;
            _chances = ReadOnlyArray.CopyOf(chances);
        }

        private EconomyInputs(EconomyInputs inputs, EconomySettings settings)
        {
            RequireFitting(settings, inputs.Profiles);
            Settings = settings;
            Profiles = inputs.Profiles;
            Campaign = inputs.Campaign;
            GreyboxForms = inputs.GreyboxForms;
            FirstCoupleLevel = inputs.FirstCoupleLevel;
            _chances = inputs._chances;
        }

        public EconomySettings Settings { get; }

        public ReadOnlyArray<PlayerProfile> Profiles { get; }

        public OddsTable Campaign { get; }

        public ReadOnlyArray<OddsTable> GreyboxForms { get; }

        public LevelNumber FirstCoupleLevel { get; }

        /// <summary>Whether any profile's skill figures are still the bots': the numbers stay provisional until P13's tester data replaces them all.</summary>
        public bool SkillIsProvisional => Profiles.Any(profile => profile.Skill.Basis == SkillBasis.Bots);

        /// <summary>The same profiles and odds under other settings.</summary>
        public EconomyInputs With(EconomySettings settings) => new EconomyInputs(this, settings);

        /// <summary>The profile's chances on each campaign level, in level order.</summary>
        public ReadOnlyArray<LevelChances> ChancesOf(int profile) => _chances[profile];

        private static void RequireFitting(EconomySettings settings, ReadOnlyArray<PlayerProfile> profiles)
        {
            if (profiles.Count == 0 || profiles.Count > MaxProfiles || profiles.Sum(profile => profile.Share.Value) != PerMille.Whole)
            {
                throw new ArgumentException("There are one to eight profiles, and their shares add up to the whole.", nameof(profiles));
            }

            if (profiles.Select(profile => profile.Name).Distinct(StringComparer.Ordinal).Count() != profiles.Count || !profiles.All(profile => IsWellFormedName(profile.Name)))
            {
                throw new ArgumentException("Profile names are distinct, 1-32 lowercase letters, digits or '-'.", nameof(profiles));
            }

            bool packsExist = profiles.All(profile => profile.Spending.Purchasing != Purchasing.Payer || profile.Spending.PackIndex < settings.Products.GoldPacks.Count);
            if (!packsExist)
            {
                throw new ArgumentException("A payer's gold pack is one the shop sells.", nameof(profiles));
            }
        }

        private static bool IsWellFormedName(string name) =>
            name.Length > 0 && name.Length <= MaxProfileNameLength
            && name.All(character => (character >= 'a' && character <= 'z') || (character >= '0' && character <= '9') || character == '-');
    }

    /// <summary>
    /// How big a simulation is: players per profile, days from the first UTC day, the seed of every stream, and how many
    /// threads may play players at once (the result does not depend on it). A run keeps the gold of every player's every
    /// day for the medians, so its players a profile times its days are at most <see cref="MaxPlayerDays"/>: with at most
    /// <see cref="EconomyInputs.MaxProfiles"/> profiles, a run's memory stays within a few hundred megabytes. Build it with
    /// named arguments.
    /// </summary>
    public sealed record EconomyRun
    {
        public const int MaxPlayerDays = 1_000_000;

        public EconomyRun(int playersPerProfile, int days, Seed seed, UtcDay firstDay, int workers)
        {
            if (playersPerProfile < 1 || days < 1 || workers < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(playersPerProfile), playersPerProfile, "A run has at least one player a profile, one day and one worker.");
            }

            if ((long)playersPerProfile * days > MaxPlayerDays)
            {
                throw new ArgumentOutOfRangeException(nameof(days), days, "A run's players a profile times its days are at most a million.");
            }

            PlayersPerProfile = playersPerProfile;
            Days = days;
            Seed = seed;
            FirstDay = firstDay;
            Workers = workers;
        }

        public int PlayersPerProfile { get; }

        public int Days { get; }

        public Seed Seed { get; }

        public UtcDay FirstDay { get; }

        public int Workers { get; }

        /// <summary>The same run with other numbers of players and days.</summary>
        public EconomyRun Sized(int playersPerProfile, int days) => new EconomyRun(playersPerProfile: playersPerProfile, days: days, seed: Seed, firstDay: FirstDay, workers: Workers);

        /// <summary>The same run on another number of workers.</summary>
        public EconomyRun WithWorkers(int workers) => new EconomyRun(playersPerProfile: PlayersPerProfile, days: Days, seed: Seed, firstDay: FirstDay, workers: workers);
    }

    /// <summary>One profile's players, summed: totals of every metric, and the gold earned on every active day, sorted.</summary>
    public sealed class ProfileResult
    {
        private readonly long[] _totals;

        public ProfileResult(PlayerProfile profile, IReadOnlyList<PlayerTally> players)
        {
            if (players.Count == 0)
            {
                throw new ArgumentException("A profile's result sums at least one player.", nameof(players));
            }

            Profile = profile;
            Players = players.Count;
            _totals = Metrics.All.Select(metric => players.Sum(player => player[metric])).ToArray();
            GoldEarnedByActiveDay = ReadOnlyArray.CopyOf(players.SelectMany(player => player.GoldEarnedByActiveDay).OrderBy(gold => gold));
            GoldEarnedByCampaignDay = ReadOnlyArray.CopyOf(players.SelectMany(player => player.GoldEarnedByCampaignDay).OrderBy(gold => gold));
        }

        public PlayerProfile Profile { get; }

        public int Players { get; }

        /// <summary>The gold every active day of every player earned by play, in ascending order.</summary>
        public ReadOnlyArray<int> GoldEarnedByActiveDay { get; }

        /// <summary>The gold every campaign day of every player earned by play, in ascending order.</summary>
        public ReadOnlyArray<int> GoldEarnedByCampaignDay { get; }

        /// <summary>The gold play earned per campaign day, in thousandths, rounded down; 0 without a campaign day.</summary>
        public long GoldEarnedPerCampaignDayThousandths =>
            GoldEarnedByCampaignDay.Count == 0 ? 0 : checked(GoldEarnedByCampaignDay.Sum(gold => (long)gold) * PerMille.Whole / GoldEarnedByCampaignDay.Count);

        /// <summary>The metric per campaign day, in thousandths, rounded down: for what happens only on campaign days, such as rescues.</summary>
        public long PerCampaignDayThousandths(Metric metric) => PerThousand(Total(metric), Total(Metric.CampaignDays));

        public long Total(Metric metric) => _totals[(int)metric];

        /// <summary>The metric per active day, in thousandths, rounded down.</summary>
        public long PerActiveDayThousandths(Metric metric) => PerThousand(Total(metric), Total(Metric.ActiveDays));

        /// <summary>The metric per player, in thousandths, rounded down.</summary>
        public long PerPlayerThousandths(Metric metric) => PerThousand(Total(metric), Players);

        /// <summary>A part metric over a whole metric, per mille, rounded down; 0 when the whole is 0.</summary>
        public long ShareOf(Metric part, Metric whole) => PerThousand(Total(part), Total(whole));

        /// <summary>
        /// The gold earned on an active day at the given per-mille rank (500 is the median): the value with that share of
        /// days at or below it, by nearest rank.
        /// </summary>
        public int GoldEarnedAtRank(int perMille) => AtRank(GoldEarnedByActiveDay, perMille);

        /// <summary>As <see cref="GoldEarnedAtRank"/>, over campaign days.</summary>
        public int GoldEarnedOnCampaignDayAtRank(int perMille) => AtRank(GoldEarnedByCampaignDay, perMille);

        /// <summary>The value with the given per-mille share of the sorted values at or below it, by nearest rank; 0 with none.</summary>
        private static int AtRank(ReadOnlyArray<int> sorted, int perMille)
        {
            if (perMille < 0 || perMille > PerMille.Whole)
            {
                throw new ArgumentOutOfRangeException(nameof(perMille), perMille, "A rank is 0-1000 per mille.");
            }

            if (sorted.Count == 0)
            {
                return 0;
            }

            long rank = Math.Max(1, ((long)perMille * sorted.Count + PerMille.Whole - 1) / PerMille.Whole);
            return sorted[(int)rank - 1];
        }

        private static long PerThousand(long part, long whole) => whole == 0 ? 0 : checked(part * PerMille.Whole / whole);
    }

    /// <summary>A simulation's result: the settings and run it played, and each profile's sums, in the profiles' order.</summary>
    public sealed class EconomyResult
    {
        public EconomyResult(EconomySettings settings, EconomyRun run, ReadOnlyArray<ProfileResult> profiles)
        {
            Settings = settings;
            Run = run;
            Profiles = profiles;
        }

        public EconomySettings Settings { get; }

        public EconomyRun Run { get; }

        public ReadOnlyArray<ProfileResult> Profiles { get; }

        public ProfileResult Of(string profile) =>
            Profiles.SingleOrDefault(result => string.Equals(result.Profile.Name, profile, StringComparison.Ordinal))
            ?? throw new ArgumentException("No profile is named " + profile + ".", nameof(profile));

        /// <summary>The population's metric per active day, in thousandths: each profile's weighted by its share, rounded down.</summary>
        public long MixPerActiveDayThousandths(Metric metric) =>
            Profiles.Sum(profile => checked(profile.PerActiveDayThousandths(metric) * profile.Profile.Share.Value)) / PerMille.Whole;

        /// <summary>The population's metric per campaign day, in thousandths: each profile's weighted by its share, rounded down.</summary>
        public long MixPerCampaignDayThousandths(Metric metric) =>
            Profiles.Sum(profile => checked(profile.PerCampaignDayThousandths(metric) * profile.Profile.Share.Value)) / PerMille.Whole;

        /// <summary>The population's share of a part metric over a whole metric, per mille: each profile's share weighted by the profile's.</summary>
        public long MixShareOf(Metric part, Metric whole) =>
            Profiles.Sum(profile => checked(profile.ShareOf(part, whole) * profile.Profile.Share.Value)) / PerMille.Whole;
    }

    /// <summary>
    /// The economy simulator (P14 item 3): every profile's players played through the run's days (<see cref="SimulatedPlayer"/>)
    /// and summed by profile. Players are independent, so they are spread over the run's workers and gathered by index:
    /// any number of workers gives the same result. A player that breaks the simulator's rules (an engine fault) is reported
    /// with its profile and number; when several do, the lowest is reported.
    /// </summary>
    public static class EconomySim
    {
        public static EconomyResult Run(EconomyInputs inputs, EconomyRun run)
        {
            int players = run.PlayersPerProfile;
            int profiles = inputs.Profiles.Count;
            var tallies = new PlayerTally[profiles * players];
            var faults = new InvalidOperationException?[tallies.Length];
            Parallel.For(0, tallies.Length, new ParallelOptions { MaxDegreeOfParallelism = run.Workers }, index =>
            {
                int profile = index / players;
                int player = index % players;
                try
                {
                    var simulated = new SimulatedPlayer(inputs.Settings, inputs.Profiles[profile], inputs.ChancesOf(profile), run.Seed, player, run.FirstDay);
                    tallies[index] = simulated.Play(run.Days);
                }
                catch (InvalidOperationException fault)
                {
                    faults[index] = new InvalidOperationException(
                        "Profile " + inputs.Profiles[profile].Name + ", player " + player.ToString(System.Globalization.CultureInfo.InvariantCulture) + ": " + fault.Message,
                        fault);
                }
            });

            InvalidOperationException? first = faults.FirstOrDefault(fault => fault is not null);
            if (first is not null)
            {
                throw first;
            }

            return new EconomyResult(
                inputs.Settings,
                run,
                ReadOnlyArray.CopyOf(inputs.Profiles.Select((profile, index) => new ProfileResult(profile, tallies.Skip(index * players).Take(players).ToList()))));
        }
    }
}
