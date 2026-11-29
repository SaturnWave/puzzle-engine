using System;

namespace PuzzleMeta
{
    /// <summary>
    /// A store product's id, such as a gold pack's: at least one printable ASCII character, with no spaces. Compared and
    /// ordered ordinally. default(ProductId) names no product, and a gold pack refuses it.
    /// </summary>
    public readonly struct ProductId : IEquatable<ProductId>
    {
        public ProductId(string value)
        {
            if (!IsPrintableAsciiWithoutSpaces(value))
            {
                throw new ArgumentException("A product id is at least one printable ASCII character, with no spaces.", nameof(value));
            }

            Value = value;
        }

        public string Value { get; }

        /// <summary>Whether this is default(ProductId), which names no product.</summary>
        internal bool IsDefault => Value is null;

        public bool Equals(ProductId other) => string.Equals(Value, other.Value, StringComparison.Ordinal);

        public override bool Equals(object? obj) => obj is ProductId other && Equals(other);

        public override int GetHashCode()
        {
            // FNV-1a (32 bits) over the characters: the same on every device, unlike the platform's randomized string
            // hash. The multiplication is meant to wrap, so it is unchecked.
            unchecked
            {
                uint hash = 2166136261;
                foreach (char character in Value ?? string.Empty)
                {
                    hash = (hash ^ character) * 16777619;
                }

                return (int)hash;
            }
        }

        public override string ToString() => Value ?? string.Empty;

        public static bool operator ==(ProductId left, ProductId right) => left.Equals(right);

        public static bool operator !=(ProductId left, ProductId right) => !left.Equals(right);

        private static bool IsPrintableAsciiWithoutSpaces(string text)
        {
            if (text is null || text.Length == 0)
            {
                return false;
            }

            foreach (char character in text)
            {
                if (character <= ' ' || character > '~')
                {
                    return false;
                }
            }

            return true;
        }
    }

    /// <summary>
    /// A gold pack as a storefront sells it: the store product, the gold it holds and its price as the store reports it.
    /// A pack holds some gold and costs some money: neither is zero.
    /// </summary>
    public sealed record GoldPack
    {
        public GoldPack(ProductId product, Gold contents, Money price)
        {
            if (product.IsDefault)
            {
                throw new ArgumentException("A gold pack names its store product.", nameof(product));
            }

            if (contents.Value == 0)
            {
                throw new ArgumentOutOfRangeException(nameof(contents), contents.Value, "A gold pack holds some gold.");
            }

            if (price.MinorUnits == 0)
            {
                throw new ArgumentOutOfRangeException(nameof(price), price.MinorUnits, "A gold pack costs some money.");
            }

            Product = product;
            Contents = contents;
            Price = price;
        }

        public ProductId Product { get; }

        public Gold Contents { get; }

        public Money Price { get; }
    }
}
