using System;
using System.Globalization;

namespace PuzzleMeta
{
    /// <summary>
    /// An amount of gold, the games' one currency: a price, a gold pack's contents, a reward or a balance. Gold is a
    /// whole number and never negative (shared-design.md §7).
    /// </summary>
    public readonly struct Gold : IEquatable<Gold>
    {
        public Gold(int value)
        {
            if (value < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "An amount of gold is never negative.");
            }

            Value = value;
        }

        public int Value { get; }

        public bool Equals(Gold other) => Value == other.Value;

        public override bool Equals(object? obj) => obj is Gold other && Equals(other);

        public override int GetHashCode() => Value;

        public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);

        public static bool operator ==(Gold left, Gold right) => left.Equals(right);

        public static bool operator !=(Gold left, Gold right) => !left.Equals(right);
    }
}
