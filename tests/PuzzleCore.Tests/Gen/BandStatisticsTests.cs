using System;
using System.Linq;
using PuzzleCore.Gen;
using Xunit;

namespace PuzzleCore.Tests.Gen
{
    /// <summary>
    /// The bands' estimators (P13's rehearsal, Q95): Wilson intervals against their textbook values, P5's rate and share
    /// standard errors and the retry's delta method against an independent calculation (Python, kept in the test as
    /// numbers), the retry's definition against a count of every pair of runs, and Q95's verdict rule at its edges.
    /// </summary>
    public sealed class BandStatisticsTests
    {
        private const double Close = 1e-12;

        [Theory]
        [InlineData(5, 10, 0.236593090512564, 0.7634069094874361)]
        [InlineData(0, 10, 0.0, 0.2775327998628892)]
        [InlineData(10, 10, 0.7224672001371107, 1.0)]
        [InlineData(872, 1000, 0.8498604138497563, 0.8912924778369906)]
        public void Wilson_intervals_are_the_textbook_values(int hits, int whole, double low, double high)
        {
            Assert.True(BandStatistics.Wilson(hits, whole).TryGet(out (double Low, double High) interval));
            Assert.Equal(low, interval.Low, 9);
            Assert.Equal(high, interval.High, 9);
        }

        [Fact]
        public void Wilson_has_no_interval_for_an_empty_whole_and_refuses_hits_outside_it()
        {
            Assert.False(BandStatistics.Wilson(0, 0).HasValue);
            Assert.Throws<ArgumentOutOfRangeException>(() => BandStatistics.Wilson(3, 2));
            Assert.Throws<ArgumentOutOfRangeException>(() => BandStatistics.Wilson(-1, 2));
        }

        [Fact]
        public void A_rate_is_hits_per_run_with_p5s_smoothed_binomial_spread()
        {
            BandEstimate one = Value(BandStatistics.RateOf(new[] { new RunCounts(Runs: 200, Whole: 200, Hits: 100) }));
            BandEstimate two = Value(BandStatistics.RateOf(new[] { new RunCounts(Runs: 200, Whole: 200, Hits: 150), new RunCounts(Runs: 200, Whole: 200, Hits: 30) }));

            Assert.Equal(0.5, one.Value, Close);
            Assert.Equal(0.035355339059327376, one.StandardError, Close);
            Assert.Equal(0.45, two.Value, Close);
            Assert.Equal(0.020068126951430117, two.StandardError, Close);
            Assert.False(BandStatistics.RateOf(Array.Empty<RunCounts>()).HasValue);
            Assert.Throws<ArgumentException>(() => BandStatistics.RateOf(new[] { new RunCounts(Runs: 200, Whole: 100, Hits: 50) }));
        }

        [Fact]
        public void A_share_is_a_ratio_of_sums_over_runs_with_p5s_delta_method()
        {
            BandEstimate one = Value(BandStatistics.ShareOf(new[] { new RunCounts(Runs: 200, Whole: 100, Hits: 50) }));
            BandEstimate two = Value(BandStatistics.ShareOf(new[] { new RunCounts(Runs: 200, Whole: 100, Hits: 50), new RunCounts(Runs: 200, Whole: 40, Hits: 30) }));

            Assert.Equal(0.5, one.Value, Close);
            Assert.Equal(0.049995193925110246, one.StandardError, Close);
            Assert.Equal(80.0 / 140, two.Value, Close);
            Assert.Equal(0.04154925747137499, two.StandardError, Close);
        }

        [Fact]
        public void A_share_with_an_empty_whole_has_no_estimate_and_bad_counts_are_refused()
        {
            Assert.False(BandStatistics.ShareOf(new[] { new RunCounts(Runs: 200, Whole: 0, Hits: 0) }).HasValue);
            Assert.Throws<ArgumentOutOfRangeException>(() => BandStatistics.ShareOf(new[] { new RunCounts(Runs: 200, Whole: 201, Hits: 0) }));
            Assert.Throws<ArgumentOutOfRangeException>(() => BandStatistics.ShareOf(new[] { new RunCounts(Runs: 200, Whole: 10, Hits: 11) }));
            Assert.Throws<ArgumentOutOfRangeException>(() => BandStatistics.ShareOf(new[] { new RunCounts(Runs: 0, Whole: 0, Hits: 0) }));
        }

        [Fact]
        public void The_retry_is_the_share_of_ordered_pairs_of_runs_whose_first_failed_and_second_won()
        {
            // Two levels' runs, true for a win: count every ordered pair of two different runs on a level by hand.
            bool[][] levels =
            {
                new[] { true, false, true, false, false },
                new[] { true, true, true, false },
            };
            int pairs = 0;
            int won = 0;
            foreach (bool[] runs in levels)
            {
                for (int first = 0; first < runs.Length; first++)
                {
                    for (int second = 0; second < runs.Length; second++)
                    {
                        if (first != second && !runs[first])
                        {
                            pairs++;
                            won += runs[second] ? 1 : 0;
                        }
                    }
                }
            }

            BandEstimate retry = Value(BandStatistics.RetryOf(levels.Select(runs => new RunCounts(Runs: runs.Length, Whole: runs.Length, Hits: runs.Count(isWon => isWon)))));

            Assert.Equal((double)won / pairs, retry.Value, Close);
        }

        [Fact]
        public void The_retrys_standard_error_is_the_delta_method_over_each_levels_binomial_wins()
        {
            BandEstimate one = Value(BandStatistics.RetryOf(new[] { new RunCounts(Runs: 4, Whole: 4, Hits: 2) }));
            BandEstimate two = Value(BandStatistics.RetryOf(new[] { new RunCounts(Runs: 200, Whole: 200, Hits: 160), new RunCounts(Runs: 200, Whole: 200, Hits: 100) }));

            Assert.Equal(4.0 / 6, one.Value, Close);
            Assert.Equal(1.0 / 3, one.StandardError, Close);
            Assert.Equal(16400.0 / 27860, two.Value, Close);
            Assert.Equal(0.029737480165085546, two.StandardError, Close);
        }

        [Fact]
        public void A_retry_needs_a_fail_and_two_runs_a_level_whose_whole_is_its_runs()
        {
            Assert.False(BandStatistics.RetryOf(new[] { new RunCounts(Runs: 200, Whole: 200, Hits: 200) }).HasValue);
            Assert.Throws<ArgumentException>(() => BandStatistics.RetryOf(new[] { new RunCounts(Runs: 200, Whole: 100, Hits: 50) }));
            Assert.Throws<ArgumentException>(() => BandStatistics.RetryOf(new[] { new RunCounts(Runs: 1, Whole: 1, Hits: 0) }));
        }

        [Fact]
        public void A_difference_of_independent_estimates_adds_their_variances()
        {
            BandEstimate difference = BandStatistics.Difference(new BandEstimate(0.7, 0.03), new BandEstimate(0.9, 0.04));

            Assert.Equal(-0.2, difference.Value, Close);
            Assert.Equal(0.05, difference.StandardError, Close);
        }

        [Theory]
        [InlineData(0.600, 0.010, 500, GoodWhen.AtLeast, BandVerdict.Met)]
        [InlineData(0.400, 0.010, 500, GoodWhen.AtLeast, BandVerdict.NotMet)]
        [InlineData(0.510, 0.010, 500, GoodWhen.AtLeast, BandVerdict.Unsettled)]
        [InlineData(0.490, 0.010, 500, GoodWhen.AtLeast, BandVerdict.Unsettled)]
        [InlineData(0.500, 0.000, 500, GoodWhen.AtLeast, BandVerdict.Met)]
        [InlineData(0.700, 0.010, 800, GoodWhen.AtMost, BandVerdict.Met)]
        [InlineData(0.900, 0.010, 800, GoodWhen.AtMost, BandVerdict.NotMet)]
        [InlineData(0.794, 0.0046, 800, GoodWhen.AtMost, BandVerdict.Unsettled)]
        [InlineData(0.800, 0.000, 800, GoodWhen.AtMost, BandVerdict.Met)]
        [InlineData(0.600, 0.010, 500, GoodWhen.Above, BandVerdict.Met)]
        [InlineData(0.400, 0.010, 500, GoodWhen.Above, BandVerdict.NotMet)]
        [InlineData(0.510, 0.010, 500, GoodWhen.Above, BandVerdict.Unsettled)]
        [InlineData(0.500, 0.000, 500, GoodWhen.Above, BandVerdict.NotMet)]
        public void The_verdict_is_met_or_not_only_when_the_whole_interval_lies_on_one_side_of_the_line(
            double value, double standardError, int line, GoodWhen goodWhen, BandVerdict verdict)
        {
            Assert.Equal(verdict, new BandLine(permille: line, goodWhen: goodWhen).VerdictOn(new BandEstimate(value, standardError)));
        }

        [Fact]
        public void The_verdict_compares_the_unrounded_ends_of_the_interval()
        {
            // The interval ends at 0.4999, below the line, though its printed end rounds up to 500 per mille.
            var justBelow = new BandEstimate(0.4999 - (BandEstimate.Z95 * 0.0001), 0.0001);

            Assert.Equal(BandVerdict.NotMet, new BandLine(permille: 500, goodWhen: GoodWhen.AtLeast).VerdictOn(justBelow));
            Assert.Equal(500, justBelow.HighPerMille(1000));
        }

        [Fact]
        public void A_line_is_0_to_1000_per_mille_with_a_known_side_and_an_estimate_is_finite()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new BandLine(permille: 1001, goodWhen: GoodWhen.AtLeast));
            Assert.Throws<ArgumentOutOfRangeException>(() => new BandLine(permille: -1, goodWhen: GoodWhen.AtMost));
            Assert.Throws<ArgumentOutOfRangeException>(() => new BandLine(permille: 500, goodWhen: (GoodWhen)7));
            Assert.Throws<ArgumentOutOfRangeException>(() => new BandEstimate(double.NaN, 0.1));
            Assert.Throws<ArgumentOutOfRangeException>(() => new BandEstimate(0.5, -0.1));
            Assert.Throws<ArgumentOutOfRangeException>(() => new BandEstimate(0.5, double.PositiveInfinity));
        }

        [Fact]
        public void Per_mille_figures_round_their_interval_outwards_within_its_limits_and_the_error_to_the_nearest_tenth()
        {
            var estimate = new BandEstimate(0.87256, 0.00641);

            Assert.Equal(64, estimate.StandardErrorTenths);
            Assert.Equal(859, estimate.LowPerMille(0));
            Assert.Equal(886, estimate.HighPerMille(1000));
            Assert.Equal(0, new BandEstimate(0.01, 0.02).LowPerMille(0));
            Assert.Equal(1000, new BandEstimate(0.99, 0.02).HighPerMille(1000));
            Assert.Equal(-60, new BandEstimate(-0.02, 0.02).LowPerMille(-1000));
            Assert.Equal(872, BandStatistics.PerMilleOf(2301, 2637));
            Assert.Equal(-12, new BandEstimate(-0.0124, 0.01).NearestPerMille);
            Assert.Equal(13, new BandEstimate(0.0125, 0.01).NearestPerMille);
            Assert.Equal(-13, new BandEstimate(-0.0125, 0.01).NearestPerMille);
            Assert.Equal(Option.Some((236, 764)), BandStatistics.WilsonPerMille(5, 10));
            Assert.Equal(Option.Some((0, 278)), BandStatistics.WilsonPerMille(0, 10));
            Assert.False(BandStatistics.WilsonPerMille(0, 0).HasValue);
            Assert.Throws<ArgumentOutOfRangeException>(() => BandStatistics.PerMilleOf(1, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => BandStatistics.PerMilleOf(3, 2));
        }

        private static BandEstimate Value(Option<BandEstimate> estimate) =>
            estimate.TryGet(out BandEstimate found) ? found : throw new InvalidOperationException("Expected an estimate.");
    }
}
