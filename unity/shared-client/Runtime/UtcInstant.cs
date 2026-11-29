#nullable enable
using System;
using System.Globalization;

namespace SharedClient
{
    /// <summary>
    /// A moment on the UTC time line, in whole seconds since 1970-01-01 00:00:00 UTC, as the device's clock gave it when
    /// something happened. The package never reads a clock: each game's Unity side reads it and passes the moment in, so
    /// the counters stay pure. Never before 1970.
    /// </summary>
    public readonly struct UtcInstant : IEquatable<UtcInstant>
    {
        private const long SecondsPerDay = 24 * 60 * 60;

        public UtcInstant(long unixSeconds)
        {
            if (unixSeconds < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(unixSeconds), unixSeconds, "A UTC instant is never before 1970.");
            }

            UnixSeconds = unixSeconds;
        }

        public long UnixSeconds { get; }

        /// <summary>The UTC day this moment falls on: a day rolls over at 00:00 UTC (E1).</summary>
        public UtcDay Day => new UtcDay(UnixSeconds / SecondsPerDay);

        /// <summary>
        /// The whole seconds from <paramref name="earlier"/> to this moment, or zero when this moment comes first: a clock
        /// that went back never counts as time passing.
        /// </summary>
        internal long SecondsSince(UtcInstant earlier) => UnixSeconds > earlier.UnixSeconds ? UnixSeconds - earlier.UnixSeconds : 0;

        public bool Equals(UtcInstant other) => UnixSeconds == other.UnixSeconds;

        public override bool Equals(object? obj) => obj is UtcInstant other && Equals(other);

        public override int GetHashCode() => UnixSeconds.GetHashCode();

        public override string ToString() => string.Concat(UnixSeconds.ToString(CultureInfo.InvariantCulture), " s UTC");

        public static bool operator ==(UtcInstant left, UtcInstant right) => left.Equals(right);

        public static bool operator !=(UtcInstant left, UtcInstant right) => !left.Equals(right);
    }

    /// <summary>A UTC calendar day, counted from 1970-01-01, which is day 0. A day rolls over at 00:00 UTC (E1).</summary>
    public readonly struct UtcDay : IEquatable<UtcDay>
    {
        public UtcDay(long number)
        {
            if (number < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(number), number, "A UTC day is never before 1970.");
            }

            Number = number;
        }

        public long Number { get; }

        public bool Equals(UtcDay other) => Number == other.Number;

        public override bool Equals(object? obj) => obj is UtcDay other && Equals(other);

        public override int GetHashCode() => Number.GetHashCode();

        public override string ToString() => string.Concat("UTC day ", Number.ToString(CultureInfo.InvariantCulture));

        public static bool operator ==(UtcDay left, UtcDay right) => left.Equals(right);

        public static bool operator !=(UtcDay left, UtcDay right) => !left.Equals(right);

        public static bool operator <(UtcDay left, UtcDay right) => left.Number < right.Number;

        public static bool operator >(UtcDay left, UtcDay right) => left.Number > right.Number;
    }
}
