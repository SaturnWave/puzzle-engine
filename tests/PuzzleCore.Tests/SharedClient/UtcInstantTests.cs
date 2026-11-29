using System;
using SharedClient;
using Xunit;

namespace PuzzleCore.Tests.SharedClient
{
    /// <summary>The shared client package's moments and days: whole seconds since 1970 in UTC, days rolling over at 00:00 UTC (E1).</summary>
    public sealed class UtcInstantTests
    {
        [Fact]
        public void A_moment_is_whole_seconds_from_1970_and_never_before()
        {
            Assert.Equal(0, new UtcInstant(0).UnixSeconds);
            Assert.Equal(1_796_000_000, new UtcInstant(1_796_000_000).UnixSeconds);
            Assert.Throws<ArgumentOutOfRangeException>(() => new UtcInstant(-1));
        }

        [Fact]
        public void A_day_rolls_over_at_midnight_utc()
        {
            Assert.Equal(new UtcDay(0), new UtcInstant(0).Day);
            Assert.Equal(new UtcDay(0), new UtcInstant(86_399).Day);
            Assert.Equal(new UtcDay(1), new UtcInstant(86_400).Day);
            Assert.Equal(new UtcDay(20_786), new UtcInstant(1_795_910_400).Day);
            Assert.Equal(new UtcDay(20_785), new UtcInstant(1_795_910_399).Day);
        }

        [Fact]
        public void The_time_since_an_earlier_moment_is_never_negative()
        {
            Assert.Equal(90, new UtcInstant(100).SecondsSince(new UtcInstant(10)));
            Assert.Equal(0, new UtcInstant(100).SecondsSince(new UtcInstant(100)));
            Assert.Equal(0, new UtcInstant(10).SecondsSince(new UtcInstant(100)));
            Assert.Equal(long.MaxValue, new UtcInstant(long.MaxValue).SecondsSince(new UtcInstant(0)));
        }

        [Fact]
        public void Days_are_numbered_from_1970_and_compare_by_number()
        {
            Assert.Equal(7, new UtcDay(7).Number);
            Assert.Throws<ArgumentOutOfRangeException>(() => new UtcDay(-1));
            Assert.True(new UtcDay(3) < new UtcDay(4));
            Assert.False(new UtcDay(4) < new UtcDay(4));
            Assert.True(new UtcDay(5) > new UtcDay(4));
            Assert.False(new UtcDay(4) > new UtcDay(4));
            Assert.True(new UtcDay(4) == new UtcDay(4));
            Assert.True(new UtcDay(4) != new UtcDay(5));
        }

        [Fact]
        public void Moments_and_days_print_without_the_culture()
        {
            Assert.Equal("1796000000 s UTC", new UtcInstant(1_796_000_000).ToString());
            Assert.Equal("UTC day 20786", new UtcDay(20_786).ToString());
            Assert.True(new UtcInstant(5) == new UtcInstant(5));
            Assert.True(new UtcInstant(5) != new UtcInstant(6));
        }
    }
}
