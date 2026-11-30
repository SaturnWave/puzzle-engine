using System;
using System.Globalization;

namespace PuzzleEconomy
{
    /// <summary>
    /// A campaign level as the player counts it: its place in the pack, from 1 (a pack leaves rejected slots out, so this is
    /// not the slot). The onboarding rules name levels this way: the fail offer from level 12, lives once level 20 is won.
    /// </summary>
    public readonly struct LevelNumber : IEquatable<LevelNumber>, IComparable<LevelNumber>
    {
        public LevelNumber(int value)
        {
            if (value < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "Levels are numbered from 1.");
            }

            Value = value;
        }

        public int Value { get; }

        /// <summary>The level after this one.</summary>
        public LevelNumber Next => new LevelNumber(checked(Value + 1));

        public bool Equals(LevelNumber other) => Value == other.Value;

        public override bool Equals(object? obj) => obj is LevelNumber other && Equals(other);

        public override int GetHashCode() => Value;

        public int CompareTo(LevelNumber other) => Value.CompareTo(other.Value);

        public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);

        public static bool operator ==(LevelNumber left, LevelNumber right) => left.Equals(right);

        public static bool operator !=(LevelNumber left, LevelNumber right) => !left.Equals(right);

        public static bool operator <(LevelNumber left, LevelNumber right) => left.Value < right.Value;

        public static bool operator >(LevelNumber left, LevelNumber right) => left.Value > right.Value;

        public static bool operator <=(LevelNumber left, LevelNumber right) => left.Value <= right.Value;

        public static bool operator >=(LevelNumber left, LevelNumber right) => left.Value >= right.Value;
    }
}
