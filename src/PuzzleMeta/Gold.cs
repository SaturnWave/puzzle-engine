using System;
using System.Globalization;

namespace PuzzleMeta
{
    /// <summary>
    /// An amount of gold, the games' one currency, such as a price, a gold pack's contents or a reward: a whole number,
    /// never negative.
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
