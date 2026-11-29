using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PuzzleCore.Randomness;

namespace PuzzleCore.Jam
{
    /// <summary>
    /// What the novelty gate compares (TC8): the lot's size, its pillars and every vehicle's anchor, length and facing, in
    /// PieceId order, with the colours relabelled by first appearance. Two lots of one shape differ at most in which
    /// colours they use, and in their covers, tags and bays.
    /// </summary>
    public readonly struct LotShape : IEquatable<LotShape>
    {
        private readonly string? _key;

        private LotShape(string key) => _key = key;

        private string Key => _key ?? string.Empty;

        public static LotShape Of(LotLevel level)
        {
            // Each colour id's label: 1 for the first colour met in PieceId order, 2 for the next; 0 is not met yet.
            var labels = new int[ColourId.MaxValue + 1];
            int met = 0;
            var vehicles = new List<string>();
            foreach (Vehicle vehicle in level.Vehicles)
            {
                if (labels[vehicle.Colour.Value] == 0)
                {
                    labels[vehicle.Colour.Value] = ++met;
                }

                vehicles.Add(string.Join(
                    ":", Number(vehicle.Anchor.Index), Number((int)vehicle.Length), Number((int)vehicle.Facing), Number(labels[vehicle.Colour.Value])));
            }

            return new LotShape(string.Concat(
                level.Size.ToString(), "|", level.Pillars.ToString(CultureInfo.InvariantCulture), "|", string.Join(";", vehicles)));
        }

        public bool Equals(LotShape other) => string.Equals(Key, other.Key, StringComparison.Ordinal);

        public override bool Equals(object? obj) => obj is LotShape other && Equals(other);

        public override int GetHashCode() => unchecked((int)SeedDerivation.Fnv1a64(Key));

        public override string ToString() => Key;

        public static bool operator ==(LotShape left, LotShape right) => left.Equals(right);

        public static bool operator !=(LotShape left, LotShape right) => !left.Equals(right);

        private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// The shapes of the last levels built in a pack, at most <see cref="Size"/> of them: the novelty gate refuses a level
    /// with one of these shapes (TC8). Immutable.
    /// </summary>
    public sealed class NoveltyWindow
    {
        /// <summary>How many levels back the gate looks (TC8).</summary>
        public const int Size = 20;

        // Oldest first.
        private readonly ReadOnlyArray<LotShape> _shapes;

        private NoveltyWindow(ReadOnlyArray<LotShape> shapes) => _shapes = shapes;

        public static NoveltyWindow Empty { get; } = new NoveltyWindow(default);

        public bool Holds(LotShape shape) => _shapes.Contains(shape);

        /// <summary>The window after building a level of this shape: it is added, and beyond <see cref="Size"/> the oldest leaves.</summary>
        public NoveltyWindow With(LotShape shape)
        {
            IEnumerable<LotShape> kept = _shapes.Count < Size ? _shapes : _shapes.Skip(1);
            return new NoveltyWindow(ReadOnlyArray.CopyOf(kept.Append(shape)));
        }
    }
}
