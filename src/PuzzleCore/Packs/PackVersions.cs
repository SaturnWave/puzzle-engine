using System;
using System.Globalization;

namespace PuzzleCore.Packs
{
    /// <summary>A pack's revision, from 1: it rises when a published pack's levels change.</summary>
    public readonly struct PackVersion : IEquatable<PackVersion>
    {
        public PackVersion(int value)
        {
            if (value < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "A pack version is at least 1.");
            }

            Value = value;
        }

        /// <summary>The version of a pack as first built.</summary>
        public static PackVersion First => new PackVersion(1);

        public int Value { get; }

        public bool Equals(PackVersion other) => Value == other.Value;

        public override bool Equals(object? obj) => obj is PackVersion other && Equals(other);

        public override int GetHashCode() => Value;

        public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);

        public static bool operator ==(PackVersion left, PackVersion right) => left.Equals(right);

        public static bool operator !=(PackVersion left, PackVersion right) => !left.Equals(right);
    }

    /// <summary>
    /// The version of a game's generator that made a pack's levels, from 1 (Q29): any change that alters generated content
    /// bumps it, and old versions are not kept runnable. Each game counts its own.
    /// </summary>
    public readonly struct GeneratorVersion : IEquatable<GeneratorVersion>
    {
        public GeneratorVersion(int value)
        {
            if (value < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "A generator version is at least 1.");
            }

            Value = value;
        }

        public int Value { get; }

        public bool Equals(GeneratorVersion other) => Value == other.Value;

        public override bool Equals(object? obj) => obj is GeneratorVersion other && Equals(other);

        public override int GetHashCode() => Value;

        public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);

        public static bool operator ==(GeneratorVersion left, GeneratorVersion right) => left.Equals(right);

        public static bool operator !=(GeneratorVersion left, GeneratorVersion right) => !left.Equals(right);
    }
}
