using System;
using System.Collections.Generic;
using System.Linq;

namespace PuzzleCore.Gen
{
    /// <summary>
    /// An estimate as a proportion, with its standard error and its 95% interval (the estimate ± 1.96 standard errors).
    /// The bands' statistics need a square root, so this file (the estimate and <see cref="BandStatistics"/>) is the one place
    /// in the generator that uses floating point: it is offline and never ships (Gen is not Unity-bound), and every figure
    /// leaves it as an integer per mille, rounded by the rules below, so a report reads the same on every machine.
    /// </summary>
    public readonly struct BandEstimate : IEquatable<BandEstimate>
    {
        /// <summary>The normal quantile of a two-sided 95% interval.</summary>
        public const double Z95 = 1.959963984540054;

        public BandEstimate(double value, double standardError)
        {
            if (double.IsNaN(value) || double.IsInfinity(value) || double.IsNaN(standardError) || double.IsInfinity(standardError) || standardError < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(standardError), standardError, "An estimate is finite, and its standard error is not negative.");
            }

            Value = value;
            StandardError = standardError;
        }

        public double Value { get; }

        public double StandardError { get; }

        /// <summary>The interval's low end, before any clipping.</summary>
        public double Low => Value - (Z95 * StandardError);

        /// <summary>The interval's high end, before any clipping.</summary>
        public double High => Value + (Z95 * StandardError);

        /// <summary>The standard error in tenths of a per mille, rounded to the nearest (half away from zero).</summary>
        public int StandardErrorTenths => checked((int)Math.Round(StandardError * 10_000, MidpointRounding.AwayFromZero));

        /// <summary>The interval's low end in per mille, rounded down (outwards), at least <paramref name="floor"/>.</summary>
        public int LowPerMille(int floor) => Math.Max(floor, checked((int)Math.Floor(Low * 1000)));

        /// <summary>The interval's high end in per mille, rounded up (outwards), at most <paramref name="ceiling"/>.</summary>
        public int HighPerMille(int ceiling) => Math.Min(ceiling, checked((int)Math.Ceiling(High * 1000)));

        /// <summary>The estimate in per mille, rounded to the nearest (half away from zero): a difference's, which has no counts.</summary>
        public int NearestPerMille => checked((int)Math.Round(Value * 1000, MidpointRounding.AwayFromZero));

        public bool Equals(BandEstimate other) => Value.Equals(other.Value) && StandardError.Equals(other.StandardError);

        public override bool Equals(object? obj) => obj is BandEstimate other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(Value, StandardError);

        public static bool operator ==(BandEstimate left, BandEstimate right) => left.Equals(right);

        public static bool operator !=(BandEstimate left, BandEstimate right) => !left.Equals(right);
    }

    /// <summary>
    /// One level's runs of one bot, counted for a share: the runs, how many fall in the share's whole, and how many of those
    /// are hits. Build it with named arguments: the three are counts of runs.
    /// </summary>
    public readonly record struct RunCounts(int Runs, int Whole, int Hits)
    {
        public RunCounts Validated() => Runs > 0 && Whole >= 0 && Whole <= Runs && Hits >= 0 && Hits <= Whole
            ? this
            : throw new ArgumentOutOfRangeException(nameof(Runs), "A level's counts are runs ≥ 1, whole in 0..runs and hits in 0..whole.");
    }

    /// <summary>Which side of a band's line is the good one (Q95's verdict rule). Closed set.</summary>
    public enum GoodWhen
    {
        /// <summary>Good at or above the line ("at least 50%").</summary>
        AtLeast,

        /// <summary>Good at or below the line (the retry band: "more than 80%" is the bad side).</summary>
        AtMost,

        /// <summary>Good only above the line ("more than 50%").</summary>
        Above,
    }

    /// <summary>Q95's verdict on one condition. Closed set.</summary>
    public enum BandVerdict
    {
        /// <summary>The whole 95% interval lies on the good side of the line.</summary>
        Met,

        /// <summary>The whole 95% interval lies on the bad side of the line.</summary>
        NotMet,

        /// <summary>The interval crosses the line.</summary>
        Unsettled,
    }

    /// <summary>A band's line in per mille, with its good side. Build it with named arguments.</summary>
    public sealed record BandLine
    {
        public BandLine(int permille, GoodWhen goodWhen)
        {
            if (permille < 0 || permille > 1000)
            {
                throw new ArgumentOutOfRangeException(nameof(permille), permille, "A band's line is 0-1000 per mille.");
            }

            if (goodWhen is not (GoodWhen.AtLeast or GoodWhen.AtMost or GoodWhen.Above))
            {
                throw new ArgumentOutOfRangeException(nameof(goodWhen), goodWhen, "Unknown good side.");
            }

            PerMille = permille;
            GoodWhen = goodWhen;
        }

        public int PerMille { get; }

        public GoodWhen GoodWhen { get; }

        /// <summary>
        /// Q95's rule: met when the whole interval is on the good side of the line, not met when the whole of it is on the bad
        /// side, unsettled otherwise. The interval's ends are compared unrounded; touching the line counts as the good side
        /// for "at least" and "at most", and as the bad side for "more than".
        /// </summary>
        public BandVerdict VerdictOn(BandEstimate estimate)
        {
            double line = PerMille / 1000.0;
            return GoodWhen switch
            {
                GoodWhen.AtLeast => estimate.Low >= line ? BandVerdict.Met : estimate.High < line ? BandVerdict.NotMet : BandVerdict.Unsettled,
                GoodWhen.AtMost => estimate.High <= line ? BandVerdict.Met : estimate.Low > line ? BandVerdict.NotMet : BandVerdict.Unsettled,
                GoodWhen.Above => estimate.Low > line ? BandVerdict.Met : estimate.High <= line ? BandVerdict.NotMet : BandVerdict.Unsettled,
                _ => throw new InvalidOperationException("GoodWhen is a closed set."),
            };
        }
    }

    /// <summary>
    /// The bands' estimators on bot runs (P13's rehearsal, Q95), with P5's standard errors (docs/grilling/p5/bands.py.txt):
    /// the levels are fixed and each level's runs are independent, so a figure's spread is each level's own binomial
    /// spread, its rates smoothed as (x + 2) / (n + 4) so a level with no hit still counts; a share is a ratio of two sums
    /// over runs, whose standard error comes from the delta method over the runs' pairs. Per-level figures use Wilson
    /// intervals (Q95).
    /// </summary>
    public static class BandStatistics
    {
        /// <summary>
        /// A rate per run over levels, as P5's rate bands are: Σ hits / Σ runs, its variance Σ runs × p(1 − p) over the
        /// levels, each level's p smoothed as (hits + 2) / (runs + 4), divided by the runs squared. Each level's Whole must be
        /// its runs; None when there are no levels.
        /// </summary>
        public static Option<BandEstimate> RateOf(IEnumerable<RunCounts> levels)
        {
            RunCounts[] counted = levels.Select(level => level.Validated()).ToArray();
            if (counted.Any(level => level.Whole != level.Runs))
            {
                throw new ArgumentException("A rate's whole is every run of a level.", nameof(levels));
            }

            long runs = counted.Sum(level => (long)level.Runs);
            if (runs == 0)
            {
                return Option.None<BandEstimate>();
            }

            double variance = 0;
            foreach (RunCounts level in counted)
            {
                double rate = (level.Hits + 2.0) / (level.Runs + 4.0);
                variance += level.Runs * rate * (1 - rate);
            }

            return Option.Some(new BandEstimate((double)counted.Sum(level => (long)level.Hits) / runs, Math.Sqrt(variance) / runs));
        }

        /// <summary>
        /// The share Σ hits / Σ whole over the levels, as a ratio of two sums over runs: per run, w = 1 when it falls in the
        /// whole and y = 1 when it is a hit (a hit always falls in the whole). Its variance is Σ over levels of the runs times
        /// the variance of y − share × w, with P(hit) smoothed as (hits + 2) / (runs + 4) and P(whole, no hit) as
        /// (whole − hits) / (runs + 4), divided by the whole squared. None when no run falls in the whole.
        /// </summary>
        public static Option<BandEstimate> ShareOf(IEnumerable<RunCounts> levels)
        {
            RunCounts[] counted = levels.Select(level => level.Validated()).ToArray();
            long whole = counted.Sum(level => (long)level.Whole);
            long hits = counted.Sum(level => (long)level.Hits);
            if (whole == 0)
            {
                return Option.None<BandEstimate>();
            }

            double share = (double)hits / whole;
            double variance = 0;
            foreach (RunCounts level in counted)
            {
                double hit = (level.Hits + 2.0) / (level.Runs + 4.0);
                double miss = (double)(level.Whole - level.Hits) / (level.Runs + 4.0);
                double mean = (hit * (1 - share)) - (miss * share);
                double second = (hit * (1 - share) * (1 - share)) + (miss * share * share);
                variance += level.Runs * (second - (mean * mean));
            }

            return Option.Some(new BandEstimate(share, Math.Sqrt(Math.Max(variance, 0)) / whole));
        }

        /// <summary>
        /// The win rate of a memoryless bot's next free retry: on each level, every ordered pair of two different runs whose
        /// first run failed, and the share of those pairs whose second run won. A bot remembers nothing between runs, so its
        /// retry is another run of the level, and this is its win rate on the levels it fails, weighted by how often it
        /// fails them: Σ fails × wins / Σ fails × (runs − 1). The standard error is the delta method over each level's
        /// binomial wins, smoothed as above. Each level's Whole is its runs and its Hits its wins; None when no run failed.
        /// </summary>
        public static Option<BandEstimate> RetryOf(IEnumerable<RunCounts> levels)
        {
            RunCounts[] counted = levels.Select(level => level.Validated()).ToArray();
            if (counted.Any(level => level.Whole != level.Runs || level.Runs < 2))
            {
                throw new ArgumentException("A retry needs at least two runs a level, each level's whole being its runs.", nameof(levels));
            }

            long pairsWon = counted.Sum(level => (long)(level.Runs - level.Hits) * level.Hits);
            long pairs = counted.Sum(level => (long)(level.Runs - level.Hits) * (level.Runs - 1));
            if (pairs == 0)
            {
                return Option.None<BandEstimate>();
            }

            double rate = (double)pairsWon / pairs;
            double variance = 0;
            foreach (RunCounts level in counted)
            {
                // d(pairsWon)/d(wins) = runs − 2 wins; d(pairs)/d(wins) = −(runs − 1).
                double slope = ((level.Runs - (2.0 * level.Hits)) + (rate * (level.Runs - 1))) / pairs;
                double won = (level.Hits + 2.0) / (level.Runs + 4.0);
                variance += slope * slope * level.Runs * won * (1 - won);
            }

            return Option.Some(new BandEstimate(rate, Math.Sqrt(variance)));
        }

        /// <summary>The difference first − second of two estimates from independent runs: their variances add.</summary>
        public static BandEstimate Difference(BandEstimate first, BandEstimate second) => new(
            first.Value - second.Value,
            Math.Sqrt((first.StandardError * first.StandardError) + (second.StandardError * second.StandardError)));

        /// <summary>
        /// The Wilson score interval of hits out of whole at 95%, as proportions, for per-level figures (Q95); None when the
        /// whole is empty.
        /// </summary>
        public static Option<(double Low, double High)> Wilson(int hits, int whole)
        {
            if (whole < 0 || hits < 0 || hits > whole)
            {
                throw new ArgumentOutOfRangeException(nameof(hits), hits, "Hits lie in 0..whole.");
            }

            if (whole == 0)
            {
                return Option.None<(double, double)>();
            }

            const double Z = BandEstimate.Z95;
            double share = (double)hits / whole;
            double denominator = 1 + (Z * Z / whole);
            double centre = (share + (Z * Z / (2.0 * whole))) / denominator;
            double half = Z * Math.Sqrt((share * (1 - share) / whole) + (Z * Z / (4.0 * whole * whole))) / denominator;
            return Option.Some((Math.Max(0, centre - half), Math.Min(1, centre + half)));
        }

        /// <summary>The Wilson interval of <see cref="Wilson"/> in per mille, rounded outwards; None when the whole is empty.</summary>
        public static Option<(int Low, int High)> WilsonPerMille(int hits, int whole) =>
            Wilson(hits, whole).TryGet(out (double Low, double High) interval)
                ? Option.Some((checked((int)Math.Floor(interval.Low * 1000)), checked((int)Math.Ceiling(interval.High * 1000))))
                : Option.None<(int, int)>();

        /// <summary>hits / whole in per mille, rounded down, as <see cref="PerMille.Of"/> rounds; whole must be positive.</summary>
        public static int PerMilleOf(long hits, long whole)
        {
            if (whole <= 0 || hits < 0 || hits > whole)
            {
                throw new ArgumentOutOfRangeException(nameof(whole), whole, "The whole is positive and the hits lie in 0..whole.");
            }

            return checked((int)(hits * 1000 / whole));
        }
    }
}
