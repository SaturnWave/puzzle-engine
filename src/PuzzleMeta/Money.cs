using System;
using System.Globalization;

namespace PuzzleMeta
{
    /// <summary>
    /// The ISO 4217 code of the currency a store prices a product in: exactly three capital letters A-Z, such as "USD",
    /// "TRY" or "JPY". Which codes exist is the store's business; only the shape is checked here. Compared ordinally.
    /// default(CurrencyCode) names no currency, and Money refuses it.
    /// </summary>
    public readonly struct CurrencyCode : IEquatable<CurrencyCode>
    {
        private const int Letters = 3;

        public CurrencyCode(string iso4217)
        {
            if (!IsThreeCapitalLetters(iso4217))
            {
                throw new ArgumentException("A currency code is three capital letters A-Z (ISO 4217).", nameof(iso4217));
            }

            Iso4217 = iso4217;
        }

        public string Iso4217 { get; }

        /// <summary>Whether this is default(CurrencyCode), which names no currency.</summary>
        internal bool IsDefault => Iso4217 is null;

        public bool Equals(CurrencyCode other) => string.Equals(Iso4217, other.Iso4217, StringComparison.Ordinal);

        public override bool Equals(object? obj) => obj is CurrencyCode other && Equals(other);

        public override int GetHashCode()
        {
            if (IsDefault)
            {
                return 0;
            }

            // The three letters read as a base-26 number: the same on every device, unlike the platform's randomized
            // string hash, and small enough that it cannot overflow.
            return (((Iso4217[0] - 'A') * 26) + (Iso4217[1] - 'A')) * 26 + (Iso4217[2] - 'A');
        }

        public override string ToString() => Iso4217 ?? string.Empty;

        public static bool operator ==(CurrencyCode left, CurrencyCode right) => left.Equals(right);

        public static bool operator !=(CurrencyCode left, CurrencyCode right) => !left.Equals(right);

        private static bool IsThreeCapitalLetters(string text)
        {
            if (text is null || text.Length != Letters)
            {
                return false;
            }

            foreach (char letter in text)
            {
                if (letter < 'A' || letter > 'Z')
                {
                    return false;
                }
            }

            return true;
        }
    }

    /// <summary>
    /// An amount of real money in the minor units of its currency, the way a store prices a product: cents for USD,
    /// kuruş for TRY, whole yen for JPY, which has no minor unit. Never negative, and always in a named currency. Turning
    /// a store's localised price into minor units, and formatting an amount for display, are the client's work.
    /// </summary>
    public readonly struct Money : IEquatable<Money>
    {
        public Money(CurrencyCode currency, long minorUnits)
        {
            if (currency.IsDefault)
            {
                throw new ArgumentException("Money is always in a named currency.", nameof(currency));
            }

            if (minorUnits < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(minorUnits), minorUnits, "An amount of money is never negative.");
            }

            Currency = currency;
            MinorUnits = minorUnits;
        }

        public CurrencyCode Currency { get; }

        public long MinorUnits { get; }

        public bool Equals(Money other) => Currency.Equals(other.Currency) && MinorUnits == other.MinorUnits;

        public override bool Equals(object? obj) => obj is Money other && Equals(other);

        public override int GetHashCode()
        {
            // Mixes the currency's hash with the amount's; a hash code may wrap, so this one is unchecked.
            unchecked
            {
                return (Currency.GetHashCode() * 397) ^ MinorUnits.GetHashCode();
            }
        }

        /// <summary>For logs and test messages only, as in "USD 50 minor units"; never for display.</summary>
        public override string ToString() =>
            string.Concat(Currency.Iso4217, " ", MinorUnits.ToString(CultureInfo.InvariantCulture), " minor units");

        public static bool operator ==(Money left, Money right) => left.Equals(right);

        public static bool operator !=(Money left, Money right) => !left.Equals(right);
    }
}
