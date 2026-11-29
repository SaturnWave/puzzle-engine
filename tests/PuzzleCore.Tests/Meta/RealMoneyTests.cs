using System;
using System.Collections.Generic;
using System.Linq;
using PuzzleMeta;
using Xunit;

namespace PuzzleCore.Tests.Meta
{
    /// <summary>
    /// The real-money label beside a gold price (shared-design.md §4, the Money row), on the brief's starting values: gold
    /// packs at $1.99 = 600, $4.99 = 1,700, $9.99 = 3,600 and $19.99 = 7,800, a spare at 150 gold and a rewind at 50.
    /// </summary>
    public sealed class RealMoneyTests
    {
        private static readonly CurrencyCode Usd = new CurrencyCode("USD");
        private static readonly CurrencyCode Jpy = new CurrencyCode("JPY");

        private static readonly Gold SparePrice = new Gold(150);
        private static readonly Gold RewindPrice = new Gold(50);

        /// <summary>The brief's four gold packs, the smallest not first, so the rate cannot come from the list's order.</summary>
        private static readonly GoldPack[] BriefStorefront =
        {
            Pack("gold_1700", 1700, Usd, 499),
            Pack("gold_7800", 7800, Usd, 1999),
            Pack("gold_600", 600, Usd, 199),
            Pack("gold_3600", 3600, Usd, 999),
        };

        [Fact]
        public void The_spare_at_150_gold_shows_50_cents_at_the_smallest_packs_rate()
        {
            // 150 × 199 ÷ 600 = 49.75 cents, rounded up.
            Assert.Equal(Shown(Usd, 50), RealMoney.For(SparePrice, BriefStorefront));
        }

        [Fact]
        public void The_rewind_at_50_gold_rounds_up_to_17_cents()
        {
            // 50 × 199 ÷ 600 = 16.58 cents.
            Assert.Equal(Shown(Usd, 17), RealMoney.For(RewindPrice, BriefStorefront));
        }

        [Theory]
        [InlineData(100, 34)]
        [InlineData(1, 1)]
        public void A_fraction_below_a_half_still_rounds_up(int gold, long cents)
        {
            // 100 × 199 ÷ 600 = 33.17 cents and 1 × 199 ÷ 600 = 0.33 cents: rounding to the nearest would understate both.
            Assert.Equal(Shown(Usd, cents), RealMoney.For(new Gold(gold), BriefStorefront));
        }

        [Theory]
        [InlineData(600, 199)]
        [InlineData(1200, 398)]
        [InlineData(0, 0)]
        public void An_exact_quotient_is_not_rounded_up(int gold, long cents)
        {
            Assert.Equal(Shown(Usd, cents), RealMoney.For(new Gold(gold), BriefStorefront));
        }

        [Theory]
        [InlineData(150, 78)]
        [InlineData(50, 26)]
        [InlineData(600, 310)]
        public void Yen_have_no_minor_unit_so_a_price_in_yen_rounds_up_to_a_whole_yen(int gold, long yen)
        {
            // 150 × 310 ÷ 600 = 77.5 yen and 50 × 310 ÷ 600 = 25.83 yen; 600 gold is the pack's own price.
            GoldPack[] yenStorefront = { Pack("gold_3600", 3600, Jpy, 1550), Pack("gold_600", 600, Jpy, 310) };

            Assert.Equal(Shown(Jpy, yen), RealMoney.For(new Gold(gold), yenStorefront));
        }

        [Fact]
        public void A_storefront_without_a_gold_pack_shows_gold_not_sold()
        {
            Assert.Equal(new RealMoneyLabel.GoldNotSold(), RealMoney.For(SparePrice, Array.Empty<GoldPack>()));
        }

        [Fact]
        public void The_smallest_pack_sets_the_rate_wherever_it_stands_in_the_storefront()
        {
            for (int start = 0; start < BriefStorefront.Length; start++)
            {
                GoldPack[] rotated = BriefStorefront.Skip(start).Concat(BriefStorefront.Take(start)).ToArray();

                Assert.Equal(Shown(Usd, 50), RealMoney.For(SparePrice, rotated));
            }
        }

        [Theory]
        [InlineData("gold.a", "gold.B")]
        [InlineData("gold_i", "gold_I")]
        public void Packs_with_equal_gold_are_ordered_by_product_id_ordinally_not_by_the_culture(string lowercaseId, string capitalId)
        {
            // Ordinally every capital letter comes before every lowercase one; a culture's order mostly puts a lowercase
            // letter before its own capital (Turkish's I and i are two letters, so only the first row tells them apart there).
            GoldPack lowercase = Pack(lowercaseId, 600, Usd, 199);
            GoldPack capital = Pack(capitalId, 600, Usd, 299);

            // 150 × 299 ÷ 600 = 74.75 cents, at the capital id's price.
            Assert.Equal(Shown(Usd, 75), RealMoney.For(SparePrice, new[] { lowercase, capital }));
            Assert.Equal(Shown(Usd, 75), RealMoney.For(SparePrice, new[] { capital, lowercase }));
        }

        [Fact]
        public void A_storefront_that_mixes_currencies_is_refused()
        {
            GoldPack[] mixed = { Pack("gold_600", 600, Usd, 199), Pack("gold_1700", 1700, new CurrencyCode("TRY"), 15999) };

            Assert.Throws<ArgumentException>(() => RealMoney.For(SparePrice, mixed));
        }

        [Fact]
        public void A_storefront_that_lists_a_product_twice_is_refused()
        {
            GoldPack[] twice = { Pack("gold_600", 600, Usd, 199), Pack("gold_3600", 3600, Usd, 999), Pack("gold_600", 600, Usd, 299) };

            Assert.Throws<ArgumentException>(() => RealMoney.For(SparePrice, twice));
        }

        [Fact]
        public void An_equivalent_beyond_a_long_overflows_instead_of_wrapping()
        {
            GoldPack[] huge = { Pack("gold_1", 1, Usd, long.MaxValue / 2) };

            Assert.Throws<OverflowException>(() => RealMoney.For(new Gold(3), huge));
        }

        private static GoldPack Pack(string product, int gold, CurrencyCode currency, long minorUnits) =>
            new GoldPack(new ProductId(product), new Gold(gold), new Money(currency, minorUnits));

        private static RealMoneyLabel Shown(CurrencyCode currency, long minorUnits) =>
            new RealMoneyLabel.Shown(new Money(currency, minorUnits));
    }
}
