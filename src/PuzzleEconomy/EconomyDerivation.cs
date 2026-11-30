using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PuzzleClient;
using PuzzleCore;
using PuzzleMeta;

namespace PuzzleEconomy
{
    /// <summary>One number P14's gate needs: its name, its value, and how the simulator reached it.</summary>
    public sealed record DerivedNumber(string Name, string Value, string Derivation);

    /// <summary>One variant of a sweep: what changed, whether it passes the sweep's test, and the figures the test reads.</summary>
    public sealed record SweepRow(string Variant, bool Passes, string Figures);

    /// <summary>A sweep over one group of settings: what it varies, its test, its rows and the variant it chose.</summary>
    public sealed record Sweep(string Name, string Test, ReadOnlyArray<SweepRow> Rows, string Chosen);

    /// <summary>The simulator's answer for P14's gate: the base run, the sweeps and the derived numbers.</summary>
    public sealed record Derivation(EconomyResult Base, ReadOnlyArray<Sweep> Sweeps, ReadOnlyArray<DerivedNumber> Numbers);

    /// <summary>
    /// Re-derives P14's numbers (P14 item 3) from a base run and three sweeps, each by a test written here before any run,
    /// and the lead's proposal until the user approves it at P14's gate:
    /// <list type="bullet">
    /// <item>Gold per UTC day: measured, by profile and for the population, on campaign days (an active day with a campaign
    /// attempt) and over all active days.</item>
    /// <item>N, K24's rewarded-ad day limit: the smallest N whose interstitials stay at least
    /// <see cref="InterstitialsKeptPerMille"/> of those with no limit, for the population. The limit spares the players who
    /// choose rewarded ads; the test keeps the interstitials it costs small.</item>
    /// <item>Lives: the starting maximum and refill if they pass, otherwise the passing variant nearest them on the sweep's
    /// grid, which always holds the starting values: a block (no
    /// life left at a new level) on at most <see cref="BlockedDaysMixPerMille"/> of the population's campaign days and
    /// <see cref="BlockedDaysProfilePerMille"/> of any profile's. Lives pace a run of fails, and should not stop a day's play.</item>
    /// <item>Insight charges: the starting rules if they pass, otherwise the passing variant nearest them on the sweep's
    /// grid, which always holds the starting rules: a wanted peek
    /// finds a charge at least <see cref="PeekFoundPerMille"/> of the time, and at most <see cref="PeekedWinsPerMille"/> of
    /// covered wins used one (scarce but reachable, Q105).</item>
    /// <item>Gold packs: the smallest holds <see cref="SparesInSmallestPack"/> spares (the brief's anchor: a spare costs
    /// about a quarter of the smallest pack's price), the larger keep the brief's ladder of gold per dollar; multiples of 50.</item>
    /// <item>The starter pack: <see cref="StarterValueTimes"/> times the smallest pack's gold for the same price, at most
    /// <see cref="StarterMostDays"/> campaign days of the regular profile's earned gold; a multiple of 50 and at least the design's 600.</item>
    /// <item>A skin: about <see cref="SkinDays"/> campaign days of a non-paying regular player's gold left after its rescues, rounded
    /// to a multiple of 50, at least <see cref="SkinLeast"/>.</item>
    /// <item>Caps that bind: every cap that held something back at least <see cref="BindsPerMille"/> times in 1,000 of a
    /// profile's campaign days, with how often.</item>
    /// </list>
    /// Blocks, fail screens and interstitials happen only on campaign days (an active day with a campaign attempt), so the
    /// tests count those days: a player's days after the campaign, with the daily alone, would only thin the shares.
    /// </summary>
    public static class EconomyDerivation
    {
        public const int InterstitialsKeptPerMille = 900;
        public const int BlockedDaysMixPerMille = 100;
        public const int BlockedDaysProfilePerMille = 200;
        public const int PeekFoundPerMille = 800;
        public const int PeekedWinsPerMille = 333;
        public const int SparesInSmallestPack = 4;
        public const int StarterValueTimes = 2;
        public const int StarterMostDays = 7;
        public const int SkinDays = 14;
        public const int SkinLeast = 250;
        public const int BindsPerMille = 10;

        /// <summary>The profile whose figures the single-profile rules read.</summary>
        public const string ReferenceProfile = "regular";

        private const int GoldStep = 50;
        private const int NoLimit = 6;
        private const int SecondsPerMinute = 60;

        private static readonly int[] LivesMaxima = { 3, 4, 5, 6, 7, 8 };
        private static readonly int[] RefillMinutes = { 15, 20, 30, 45, 60 };
        private static readonly int[] ChargeMaxima = { 2, 3, 4 };
        private static readonly int[] CoveredWinsPerCharge = { 2, 3, 4, 5 };
        private static readonly int[] ChargesPerDaily = { 0, 1 };

        private static readonly Metric[] GoldEarnedByPlay =
        {
            Metric.GoldFromPlainWins, Metric.GoldFromCoveredWins, Metric.GoldFromStars, Metric.GoldFromDaily, Metric.GoldFromStreak,
        };

        /// <summary>The base run on <paramref name="baseRun"/>, then the sweeps on <paramref name="sweepRun"/>, and the numbers.</summary>
        public static Derivation Run(EconomyInputs inputs, EconomyRun baseRun, EconomyRun sweepRun)
        {
            if (!HasReferenceProfile(inputs))
            {
                throw new ArgumentException("The profiles include the reference profile, " + ReferenceProfile + ".", nameof(inputs));
            }

            EconomyResult result = EconomySim.Run(inputs, baseRun);
            Sweep limit = RewardedAdDayLimitSweep(inputs, sweepRun);
            Sweep lives = LivesSweep(inputs, sweepRun);
            Sweep insight = InsightSweep(inputs, sweepRun);
            var numbers = new List<DerivedNumber> { GoldPerDay(result) };
            numbers.Add(new DerivedNumber("rewarded-ad day limit N", limit.Chosen, limit.Test));
            numbers.Add(new DerivedNumber("lives: maximum and refill", lives.Chosen, lives.Test));
            numbers.Add(new DerivedNumber("Insight charges", insight.Chosen, insight.Test));
            numbers.AddRange(Products(inputs.Settings, result));
            numbers.Add(BindingCaps(result));
            return new Derivation(result, ReadOnlyArray.Of(limit, lives, insight), ReadOnlyArray.CopyOf(numbers));
        }

        /// <summary>Whether the profiles include <see cref="ReferenceProfile"/>, whose figures the packs, the starter pack and the skin read.</summary>
        public static bool HasReferenceProfile(EconomyInputs inputs) =>
            inputs.Profiles.Any(profile => string.Equals(profile.Name, ReferenceProfile, StringComparison.Ordinal));

        /// <summary>Gold earned by play per active day (never bought gold), in thousandths.</summary>
        public static long GoldEarnedPerActiveDayThousandths(ProfileResult profile) =>
            GoldEarnedByPlay.Sum(metric => profile.PerActiveDayThousandths(metric));

        /// <summary>Gold spent on rescues (spares and rewinds) per campaign day, the only days with rescues, in thousandths.</summary>
        public static long RescueGoldPerCampaignDayThousandths(ProfileResult profile) =>
            profile.PerCampaignDayThousandths(Metric.GoldOnSpares) + profile.PerCampaignDayThousandths(Metric.GoldOnRewinds);

        /// <summary>
        /// The daily gold note's figure (shared §7): gold earned by play on campaign days, the days a player still plays the
        /// campaign, which the note's "about 12 levels a day" describes; over all active days too, which a player's days
        /// after the campaign (the daily alone) bring down.
        /// </summary>
        private static DerivedNumber GoldPerDay(EconomyResult result)
        {
            long campaignMix = result.Profiles.Sum(profile => profile.GoldEarnedPerCampaignDayThousandths * profile.Profile.Share.Value) / PerMille.Whole;
            long activeMix = result.Profiles.Sum(profile => GoldEarnedPerActiveDayThousandths(profile) * profile.Profile.Share.Value) / PerMille.Whole;
            string byProfile = string.Join("; ", result.Profiles.Select(profile => string.Concat(
                profile.Profile.Name, " ", Whole(profile.GoldEarnedPerCampaignDayThousandths),
                " (median ", Number(profile.GoldEarnedOnCampaignDayAtRank(500)), ", p10-p90 ", Number(profile.GoldEarnedOnCampaignDayAtRank(100)), "-",
                Number(profile.GoldEarnedOnCampaignDayAtRank(900)),
                "; wins ", Whole(profile.PerCampaignDayThousandths(Metric.GoldFromPlainWins) + profile.PerCampaignDayThousandths(Metric.GoldFromCoveredWins)),
                " and stars ", Whole(profile.PerCampaignDayThousandths(Metric.GoldFromStars)),
                " a campaign day; the daily ", Whole(profile.PerActiveDayThousandths(Metric.GoldFromDaily)),
                " and the streak ", Whole(profile.PerActiveDayThousandths(Metric.GoldFromStreak)),
                " an active day; ", Whole(GoldEarnedPerActiveDayThousandths(profile)), " over all active days; rescues spent ",
                Whole(RescueGoldPerCampaignDayThousandths(profile)), " a campaign day)")));
            return new DerivedNumber(
                "gold per UTC day",
                Whole(campaignMix) + " a campaign day for the population mix (" + Whole(activeMix) + " over all active days)",
                "measured over " + Number(result.Run.Days) + " days: gold earned by play (wins, stars, the daily, the streak), mean by profile on campaign days: " + byProfile);
        }

        private static Sweep RewardedAdDayLimitSweep(EconomyInputs inputs, EconomyRun run)
        {
            var results = new List<(int Ads, EconomyResult Result)>();
            for (int ads = 1; ads <= NoLimit; ads++)
            {
                results.Add((ads, EconomySim.Run(inputs.With(inputs.Settings with { RewardedAdDayLimit = new RewardedAdDayLimit(ads) }), run)));
            }

            long unlimited = results[NoLimit - 1].Result.MixPerCampaignDayThousandths(Metric.Interstitials);
            var rows = results.Select(variant =>
            {
                long shown = variant.Result.MixPerCampaignDayThousandths(Metric.Interstitials);
                bool passes = shown * PerMille.Whole >= unlimited * InterstitialsKeptPerMille;
                string figures = string.Concat(
                    "interstitials per campaign day ", Thousandths(shown), " (", Number((int)PerMilleOf(shown, unlimited)), "‰ of no limit); campaign days cut ",
                    string.Join(", ", variant.Result.Profiles.Select(profile => profile.Profile.Name + " " + Number((int)profile.ShareOf(Metric.DaysCutByRewardedAdLimit, Metric.CampaignDays)) + "‰")));
                return new SweepRow(variant.Ads == NoLimit ? "N = 6 (no limit)" : "N = " + Number(variant.Ads), passes, figures);
            }).ToList();
            int chosen = results.First(variant => variant.Result.MixPerCampaignDayThousandths(Metric.Interstitials) * PerMille.Whole >= unlimited * InterstitialsKeptPerMille).Ads;
            return new Sweep(
                "rewarded-ad day limit N",
                "the smallest N whose interstitials per campaign day, for the population mix, stay at least " + Number(InterstitialsKeptPerMille) + "‰ of those with no limit",
                ReadOnlyArray.CopyOf(rows),
                chosen >= NoLimit ? "no limit binds (N = 6 or more)" : Number(chosen));
        }

        private static Sweep LivesSweep(EconomyInputs inputs, EconomyRun run)
        {
            LivesRules start = inputs.Settings.Lives;
            int[] maxima = GridWith(LivesMaxima, start.Max);
            long[] refills = GridWith(RefillMinutes.Select(minutes => (long)minutes * SecondsPerMinute), start.Refill.Seconds);
            var rows = new List<(int Max, long Refill, bool Passes, string Figures)>();
            foreach (int max in maxima)
            {
                foreach (long refill in refills)
                {
                    var lives = new LivesRules(max: max, refill: new Duration(refill), startWhenWon: start.StartWhenWon, lifeAdsPerDay: start.LifeAdsPerDay);
                    EconomyResult result = EconomySim.Run(inputs.With(inputs.Settings with { Lives = lives }), run);
                    long mix = result.MixShareOf(Metric.BlockedDays, Metric.CampaignDays);
                    long worst = result.Profiles.Max(profile => profile.ShareOf(Metric.BlockedDays, Metric.CampaignDays));
                    bool passes = mix <= BlockedDaysMixPerMille && worst <= BlockedDaysProfilePerMille;
                    string figures = string.Concat(
                        "blocked campaign days ", Number((int)mix), "‰ (", string.Join(", ", result.Profiles.Select(profile =>
                            profile.Profile.Name + " " + Number((int)profile.ShareOf(Metric.BlockedDays, Metric.CampaignDays)) + "‰")),
                        "); attempts lost per campaign day ", Thousandths(result.MixPerCampaignDayThousandths(Metric.AttemptsLostToBlocks)),
                        "; life ads per campaign day ", Thousandths(result.MixPerCampaignDayThousandths(Metric.LifeAds)));
                    rows.Add((max, refill, passes, figures));
                }
            }

            int startMax = Array.IndexOf(maxima, start.Max);
            int startRefill = Array.IndexOf(refills, start.Refill.Seconds);
            string chosen = rows.Where(row => row.Passes)
                .OrderBy(row => Math.Abs(Array.IndexOf(maxima, row.Max) - startMax) + Math.Abs(Array.IndexOf(refills, row.Refill) - startRefill))
                .ThenByDescending(row => row.Max)
                .ThenBy(row => row.Refill)
                .Select(row => Number(row.Max) + " lives, one back every " + RefillName(row.Refill))
                .FirstOrDefault() ?? "none of the variants passes";
            return new Sweep(
                "lives",
                "the starting maximum and refill if they pass, else the passing variant nearest them on the grid (3-8 lives, 15-60 minutes, and the starting values): "
                + "blocked days at most " + Number(BlockedDaysMixPerMille) + "‰ of the population's campaign days and " + Number(BlockedDaysProfilePerMille) + "‰ of any profile's",
                ReadOnlyArray.CopyOf(rows.Select(row => new SweepRow(Number(row.Max) + " lives, " + RefillShortName(row.Refill), row.Passes, row.Figures))),
                chosen);
        }

        private static Sweep InsightSweep(EconomyInputs inputs, EconomyRun run)
        {
            InsightRules start = inputs.Settings.Insight;
            var rows = new List<(InsightRules Rules, bool Passes, string Figures)>();
            foreach (int max in GridWith(ChargeMaxima, start.Max))
            {
                foreach (int perWins in GridWith(CoveredWinsPerCharge, start.CoveredWinsPerCharge))
                {
                    foreach (int perDaily in GridWith(ChargesPerDaily, start.PerDailySolved))
                    {
                        var rules = new InsightRules(
                            whenTaught: Math.Min(start.WhenTaught, max), coveredWinsPerCharge: perWins, perDailySolved: perDaily, max: max, taughtAtLevel: start.TaughtAtLevel);
                        EconomyResult result = EconomySim.Run(inputs.With(inputs.Settings with { Insight = rules }), run);
                        long found = PeekFound(result);
                        long peeked = result.MixShareOf(Metric.CoveredLevelsWonAfterPeek, Metric.CoveredLevelsWon);
                        bool passes = found >= PeekFoundPerMille && peeked <= PeekedWinsPerMille;
                        string figures = string.Concat(
                            "a wanted peek found a charge ", Number((int)found), "‰; covered wins after a peek ", Number((int)peeked),
                            "‰; charges lost at the cap ", Number((int)result.MixShareOf(Metric.InsightChargesLost, Metric.InsightCharges)), "‰");
                        rows.Add((rules, passes, figures));
                    }
                }
            }

            var chosen = rows.Where(row => row.Passes)
                .OrderBy(row => Math.Abs(row.Rules.Max - start.Max) + Math.Abs(row.Rules.CoveredWinsPerCharge - start.CoveredWinsPerCharge) + Math.Abs(row.Rules.PerDailySolved - start.PerDailySolved))
                .ThenBy(row => row.Rules.Max)
                .ThenByDescending(row => row.Rules.CoveredWinsPerCharge)
                .Select(row => InsightName(row.Rules))
                .FirstOrDefault() ?? "none of the variants passes";
            return new Sweep(
                "Insight charges",
                "the starting rules if they pass, else the passing variant nearest them on the grid (at most 2-4 charges, 2-5 covered wins a charge, "
                + "0-1 a daily, and the starting rules): a wanted peek finds a charge at least "
                + Number(PeekFoundPerMille) + "‰ of the time, and at most " + Number(PeekedWinsPerMille) + "‰ of covered wins used one, for the population mix",
                ReadOnlyArray.CopyOf(rows.Select(row => new SweepRow(InsightName(row.Rules), row.Passes, row.Figures))),
                chosen);
        }

        /// <summary>Of the peeks players wanted, the share that found a charge, per mille, for the population mix.</summary>
        private static long PeekFound(EconomyResult result) =>
            result.Profiles.Sum(profile =>
            {
                long wanted = profile.Total(Metric.Peeks) + profile.Total(Metric.PeeksWantedWithoutCharge);
                long found = wanted == 0 ? PerMille.Whole : profile.Total(Metric.Peeks) * PerMille.Whole / wanted;
                return found * profile.Profile.Share.Value;
            }) / PerMille.Whole;

        private static string InsightName(InsightRules rules) => string.Concat(
            Number(rules.WhenTaught), " when taught, +1 per ", Number(rules.CoveredWinsPerCharge), " covered wins, +", Number(rules.PerDailySolved),
            " per daily solved, at most ", Number(rules.Max));

        private static IEnumerable<DerivedNumber> Products(EconomySettings settings, EconomyResult result)
        {
            ProfileResult regular = result.Of(ReferenceProfile);
            long earned = regular.GoldEarnedPerCampaignDayThousandths;
            GoldPack smallest = settings.Products.GoldPacks.OrderBy(pack => pack.Contents.Value).First();
            int smallestGold = settings.Prices.Spare.Value * SparesInSmallestPack;
            // Keeping each pack's gold per unit of money in the same ratio to the smallest's scales every pack's gold by
            // the smallest's new gold over its old.
            var packs = settings.Products.GoldPacks.OrderBy(pack => pack.Price.MinorUnits).Select(pack =>
            {
                long gold = RoundDown((long)smallestGold * pack.Contents.Value / smallest.Contents.Value);
                return string.Concat(Price(pack.Price), " = ", Number((int)gold), " (", Days(gold, earned), " campaign days of the regular's earned gold)");
            });
            yield return new DerivedNumber(
                "gold packs",
                string.Join("; ", packs),
                string.Concat(
                    "the smallest pack holds ", Number(SparesInSmallestPack), " spares at ", Number(settings.Prices.Spare.Value),
                    " gold (the brief's anchor: a spare costs about ", Price(new Money(smallest.Price.Currency, CeilingOf(smallest.Price.MinorUnits * settings.Prices.Spare.Value, smallestGold))),
                    "); the larger keep the brief's ladder of gold per dollar; rounded down to multiples of 50. The regular profile earns ",
                    Whole(earned), " gold a campaign day and spends ", Whole(RescueGoldPerCampaignDayThousandths(regular)), " on rescues; it wanted ",
                    Thousandths(regular.PerCampaignDayThousandths(Metric.SparesWantedUnaffordable) + regular.PerCampaignDayThousandths(Metric.RewindsWantedUnaffordable)),
                    " rescues a campaign day it could not pay."));

            long starter = Math.Max(600, Math.Min(RoundDown((long)StarterValueTimes * smallestGold * settings.Products.Starter.Price.MinorUnits / smallest.Price.MinorUnits), RoundDown(StarterMostDays * earned / PerMille.Whole)));
            yield return new DerivedNumber(
                "starter pack",
                Number((int)starter) + " gold and its own skin, for " + Price(settings.Products.Starter.Price),
                string.Concat(
                    Number(StarterValueTimes), " times the smallest pack's gold for the same price, at most ", Number(StarterMostDays),
                    " campaign days of the regular profile's earned gold (", Whole(earned * StarterMostDays), "), at least the design's 600; a multiple of 50"));

            long surplus = earned - RescueGoldPerCampaignDayThousandths(regular);
            long skin = Math.Max(SkinLeast, RoundToNearest(SkinDays * surplus / PerMille.Whole));
            yield return new DerivedNumber(
                "skin price",
                Number((int)skin) + " gold",
                string.Concat(
                    "about ", Number(SkinDays), " campaign days of the regular profile's gold left after rescues (", Whole(surplus),
                    " a day), to the nearest multiple of 50, at least ", Number(SkinLeast)));
        }

        private static DerivedNumber BindingCaps(EconomyResult result)
        {
            var caps = new (Metric Metric, string Name)[]
            {
                (Metric.FailScreensWithheldByCap, "4 fail screens a game session"),
                (Metric.AdsWithheldPerAttempt, "1 rewarded ad an attempt"),
                (Metric.AdsWithheldPerSession, "2 rewarded ads a game session"),
                (Metric.AdsWithheldPerDay, "5 rewarded ads a UTC day"),
                (Metric.LifeAdsWithheldLifeAdLimit, "3 life ads a UTC day"),
                (Metric.LifeAdsWithheldSharedCaps, "the shared caps on a life ad"),
                (Metric.SkippedRewardedAdDayLimit, "the rewarded-ad day limit N (interstitials)"),
                (Metric.SkippedInterstitialDayLimit, "6 interstitials a UTC day"),
                (Metric.SkippedTooSoon, "4 minutes between interstitials"),
                (Metric.SkippedTooFewWins, "3 won levels between interstitials"),
                (Metric.SkippedRecentRewardedAd, "5 minutes after a rewarded ad (interstitials)"),
                (Metric.SkippedRecentPurchase, "7 days after a purchase (interstitials)"),
                (Metric.SkippedFirstThreeDays, "the first 72 hours (interstitials)"),
            };
            IEnumerable<string> binding = caps
                .Select(cap => (cap.Name, Per: result.Profiles.Select(profile => (profile.Profile.Name, Value: profile.PerCampaignDayThousandths(cap.Metric))).ToList()))
                .Where(cap => cap.Per.Any(profile => profile.Value >= BindsPerMille))
                .Select(cap => cap.Name + " (held back per campaign day: " + string.Join(", ", cap.Per.Select(profile => profile.Name + " " + Thousandths(profile.Value))) + ")");
            string value = string.Join("; ", binding);
            return new DerivedNumber(
                "caps that bind",
                value.Length == 0 ? "none" : value,
                "a cap binds when it held something back at least " + Number(BindsPerMille) + " times in 1,000 campaign days of some profile");
        }

        /// <summary>A sweep's grid with the starting value added when it is off the grid, in ascending order, so the start is always simulated.</summary>
        private static T[] GridWith<T>(IEnumerable<T> grid, T start) => grid.Append(start).Distinct().OrderBy(value => value).ToArray();

        private static string RefillName(long seconds) =>
            seconds % SecondsPerMinute == 0 ? Number(seconds / SecondsPerMinute) + " minutes" : Number(seconds) + " seconds";

        private static string RefillShortName(long seconds) =>
            seconds % SecondsPerMinute == 0 ? Number(seconds / SecondsPerMinute) + " min" : Number(seconds) + " s";

        private static string Days(long gold, long earnedThousandths) => earnedThousandths == 0 ? "-" : Thousandths(gold * PerMille.Whole * PerMille.Whole / earnedThousandths);

        private static long PerMilleOf(long part, long whole) => whole == 0 ? 0 : part * PerMille.Whole / whole;

        private static long RoundDown(long gold) => gold / GoldStep * GoldStep;

        private static long RoundToNearest(long gold) => (gold + GoldStep / 2) / GoldStep * GoldStep;

        private static long CeilingOf(long dividend, long divisor) => (dividend + divisor - 1) / divisor;

        /// <summary>A price for the report: dollars and cents in USD, otherwise the minor units with the currency's code.</summary>
        private static string Price(Money money) => money.Currency.Iso4217 == "USD"
            ? string.Concat(
                "$", (money.MinorUnits / 100).ToString(System.Globalization.CultureInfo.InvariantCulture), ".",
                (money.MinorUnits % 100).ToString("00", System.Globalization.CultureInfo.InvariantCulture))
            : money.ToString();

        private static string Whole(long thousandths) => (thousandths / PerMille.Whole).ToString(System.Globalization.CultureInfo.InvariantCulture);

        private static string Thousandths(long thousandths) => string.Concat(
            (thousandths / PerMille.Whole).ToString(System.Globalization.CultureInfo.InvariantCulture), ".",
            (thousandths % PerMille.Whole / 10).ToString("00", System.Globalization.CultureInfo.InvariantCulture));

        private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

        private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);
    }
}
