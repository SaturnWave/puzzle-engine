using System;
using System.Collections.Generic;
using System.Linq;

namespace PuzzleMeta
{
    /// <summary>What a gold price shows in real money. Closed set.</summary>
    public abstract record RealMoneyLabel
    {
        private RealMoneyLabel()
        {
        }

        /// <summary>The gold price's real-money equivalent, at the rate of the storefront's smallest gold pack, rounded up.</summary>
        public sealed record Shown(Money Equivalent) : RealMoneyLabel;

        /// <summary>The storefront sells no gold pack, so a gold price has no real-money equivalent.</summary>
        public sealed record GoldNotSold : RealMoneyLabel;
    }

    /// <summary>
    /// The real-money equivalent shown beside every gold price, on the same screen (K24; confirmed on 2026-11-07). Prices
    /// are inputs (Q43): the gold price and the storefront both come from the caller.
    /// </summary>
    public static class RealMoney
    {
        /// <summary>
        /// The label of a gold price in a storefront. With no gold pack it is GoldNotSold. Otherwise it is the price at the
        /// rate of the storefront's smallest pack (the fewest gold, ties broken by product id, ordinally), in that pack's
        /// currency, rounded up to a whole minor unit: ⌈price × pack price ÷ pack gold⌉. So 150 gold, with $1.99 for 600
        /// as the smallest pack, shows 50 cents. A storefront prices every pack in one currency and lists each product
        /// once; any other is refused. The arithmetic is checked: when price × pack price, or that product plus the pack's
        /// gold less one, is beyond a long, it throws OverflowException, even where the quotient would fit.
        /// </summary>
        public static RealMoneyLabel For(Gold price, IReadOnlyList<GoldPack> storefront)
        {
            RequireOneCurrencyAndDistinctProducts(storefront);
            if (storefront.Count == 0)
            {
                return new RealMoneyLabel.GoldNotSold();
            }

            GoldPack smallest = storefront
                .OrderBy(pack => pack.Contents.Value)
                .ThenBy(pack => pack.Product.Value, StringComparer.Ordinal)
                .First();
            long equivalent = CeilingOfQuotient(price.Value * smallest.Price.MinorUnits, smallest.Contents.Value);
            return new RealMoneyLabel.Shown(new Money(smallest.Price.Currency, equivalent));
        }

        private static void RequireOneCurrencyAndDistinctProducts(IReadOnlyList<GoldPack> storefront)
        {
            var products = new HashSet<ProductId>();
            for (int index = 0; index < storefront.Count; index++)
            {
                GoldPack pack = storefront[index];
                if (pack.Price.Currency != storefront[0].Price.Currency)
                {
                    throw new ArgumentException("A storefront prices every gold pack in one currency.", nameof(storefront));
                }

                if (!products.Add(pack.Product))
                {
                    throw new ArgumentException("A storefront lists each product once.", nameof(storefront));
                }
            }
        }

        /// <summary>⌈dividend ÷ divisor⌉ for a dividend of zero or more and a divisor of one or more, as (a + c − 1) / c.</summary>
        private static long CeilingOfQuotient(long dividend, long divisor) => (dividend + divisor - 1) / divisor;
    }
}
