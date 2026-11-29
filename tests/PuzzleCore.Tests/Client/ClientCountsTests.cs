using System;
using PuzzleClient;
using Xunit;

namespace PuzzleCore.Tests.Client
{
    /// <summary>The client rules' durations and counts: whole numbers, never negative.</summary>
    public sealed class ClientCountsTests
    {
        [Fact]
        public void A_duration_is_whole_seconds_of_zero_or_more()
        {
            Assert.Equal(0, new Duration(0).Seconds);
            Assert.Equal(60, Duration.FromMinutes(1).Seconds);
            Assert.Equal(3600, Duration.FromHours(1).Seconds);
            Assert.Equal(86400, Duration.FromDays(1).Seconds);
            Assert.Throws<ArgumentOutOfRangeException>(() => new Duration(-1));
            Assert.Throws<ArgumentOutOfRangeException>(() => Duration.FromMinutes(-1));
        }

        [Fact]
        public void Durations_compare_by_their_seconds()
        {
            Assert.True(new Duration(239) < Duration.FromMinutes(4));
            Assert.False(new Duration(240) < Duration.FromMinutes(4));
            Assert.True(new Duration(241) > Duration.FromMinutes(4));
            Assert.False(new Duration(240) > Duration.FromMinutes(4));
            Assert.Equal(new Duration(240), Duration.FromMinutes(4));
            Assert.Equal("240 s", Duration.FromMinutes(4).ToString());
        }

        [Fact]
        public void Interstitial_and_won_level_counts_are_never_negative()
        {
            Assert.Equal(6, new InterstitialCount(6).Value);
            Assert.Equal(3, new WonLevelCount(3).Value);
            Assert.Throws<ArgumentOutOfRangeException>(() => new InterstitialCount(-1));
            Assert.Throws<ArgumentOutOfRangeException>(() => new WonLevelCount(-1));
        }
    }
}
