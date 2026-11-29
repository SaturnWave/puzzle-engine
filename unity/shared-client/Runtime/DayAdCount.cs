#nullable enable
using System;
using PuzzleCore;

namespace SharedClient
{
    /// <summary>
    /// The rewarded ads watched on one UTC day: the day and its count, kept together so the day's count can never stand
    /// where the game session's count belongs, or be read for another day.
    /// </summary>
    public readonly struct DayAdCount : IEquatable<DayAdCount>
    {
        public DayAdCount(UtcDay day, AdCount ads)
        {
            Day = day;
            Ads = ads;
        }

        public UtcDay Day { get; }

        public AdCount Ads { get; }

        /// <summary>The ads watched on <paramref name="day"/>: this count on its own day, and zero on any other.</summary>
        public AdCount On(UtcDay day) => day == Day ? Ads : new AdCount(0);

        public bool Equals(DayAdCount other) => Day == other.Day && Ads == other.Ads;

        public override bool Equals(object? obj) => obj is DayAdCount other && Equals(other);

        public override int GetHashCode() => unchecked((Day.GetHashCode() * 397) ^ Ads.GetHashCode());

        public override string ToString() => string.Concat(Ads.ToString(), " on ", Day.ToString());

        public static bool operator ==(DayAdCount left, DayAdCount right) => left.Equals(right);

        public static bool operator !=(DayAdCount left, DayAdCount right) => !left.Equals(right);
    }
}
