using System;
using System.Globalization;

namespace PuzzleClient
{
    /// <summary>
    /// A length of time in whole seconds, such as the time since the app's first launch. The shared client package reads
    /// its clock and passes the difference, rounded down; the rules never read a clock (TC7). Never negative: the client
    /// passes zero when its clock has gone back, which can only hold an interstitial back.
    /// </summary>
    public readonly struct Duration : IEquatable<Duration>
    {
        private const long SecondsPerMinute = 60;
        private const long SecondsPerHour = 60 * SecondsPerMinute;
        private const long SecondsPerDay = 24 * SecondsPerHour;

        public Duration(long seconds)
        {
            if (seconds < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(seconds), seconds, "A duration is never negative.");
            }

            Seconds = seconds;
        }

        public long Seconds { get; }

        public static Duration FromMinutes(int minutes) => new Duration(minutes * SecondsPerMinute);

        public static Duration FromHours(int hours) => new Duration(hours * SecondsPerHour);

        public static Duration FromDays(int days) => new Duration(days * SecondsPerDay);

        public bool Equals(Duration other) => Seconds == other.Seconds;

        public override bool Equals(object? obj) => obj is Duration other && Equals(other);

        public override int GetHashCode() => Seconds.GetHashCode();

        public override string ToString() => string.Concat(Seconds.ToString(CultureInfo.InvariantCulture), " s");

        public static bool operator ==(Duration left, Duration right) => left.Equals(right);

        public static bool operator !=(Duration left, Duration right) => !left.Equals(right);

        public static bool operator <(Duration left, Duration right) => left.Seconds < right.Seconds;

        public static bool operator >(Duration left, Duration right) => left.Seconds > right.Seconds;
    }

    /// <summary>Interstitials shown. Never negative.</summary>
    public readonly struct InterstitialCount : IEquatable<InterstitialCount>
    {
        public InterstitialCount(int value)
        {
            if (value < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "An interstitial count is never negative.");
            }

            Value = value;
        }

        public int Value { get; }

        public bool Equals(InterstitialCount other) => Value == other.Value;

        public override bool Equals(object? obj) => obj is InterstitialCount other && Equals(other);

        public override int GetHashCode() => Value;

        public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);

        public static bool operator ==(InterstitialCount left, InterstitialCount right) => left.Equals(right);

        public static bool operator !=(InterstitialCount left, InterstitialCount right) => !left.Equals(right);
    }

    /// <summary>Won levels: the games the interstitial rules count, as only won levels count as completed games (Q33). Never negative.</summary>
    public readonly struct WonLevelCount : IEquatable<WonLevelCount>
    {
        public WonLevelCount(int value)
        {
            if (value < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "A count of won levels is never negative.");
            }

            Value = value;
        }

        public int Value { get; }

        public bool Equals(WonLevelCount other) => Value == other.Value;

        public override bool Equals(object? obj) => obj is WonLevelCount other && Equals(other);

        public override int GetHashCode() => Value;

        public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);

        public static bool operator ==(WonLevelCount left, WonLevelCount right) => left.Equals(right);

        public static bool operator !=(WonLevelCount left, WonLevelCount right) => !left.Equals(right);
    }
}
