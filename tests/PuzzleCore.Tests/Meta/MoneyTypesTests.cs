using System;
using PuzzleMeta;
using Xunit;

namespace PuzzleCore.Tests.Meta
{
    /// <summary>The money types' rules (shared-design.md §7): whole numbers, never negative, always in a named currency.</summary>
    public sealed class MoneyTypesTests
    {
        private static readonly CurrencyCode Usd = new CurrencyCode("USD");

        [Fact]
        public void Gold_is_a_whole_number_of_zero_or_more()
        {
            Assert.Equal(0, new Gold(0).Value);
            Assert.Equal(7800, new Gold(7800).Value);
            Assert.Throws<ArgumentOutOfRangeException>(() => new Gold(-1));
        }

        [Fact]
        public void Gold_compares_by_value_and_prints_without_the_device_culture()
        {
            Assert.Equal(new Gold(1700), new Gold(1700));
            Assert.NotEqual(new Gold(1700), new Gold(600));
            Assert.Equal(new Gold(1700).GetHashCode(), new Gold(1700).GetHashCode());
            Assert.Equal("1700", new Gold(1700).ToString());
        }

        [Theory]
        [InlineData("USD")]
        [InlineData("TRY")]
        [InlineData("JPY")]
        [InlineData("SEK")]
        public void A_currency_code_is_three_capital_letters(string code)
        {
            Assert.Equal(code, new CurrencyCode(code).Iso4217);
            Assert.Equal(code, new CurrencyCode(code).ToString());
        }

        [Theory]
        [InlineData("")]
        [InlineData("US")]
        [InlineData("USDD")]
        [InlineData("usd")]
        [InlineData("Usd")]
        [InlineData("U5D")]
        [InlineData(" TRY")]
        [InlineData("TR ")]
        [InlineData("ÜSD")]
        [InlineData("İSK")]
        public void Any_other_currency_code_is_refused(string code)
        {
            // Ü and Turkish's dotted capital İ are capital letters, but not A-Z.
            Assert.Throws<ArgumentException>(() => new CurrencyCode(code));
        }

        [Fact]
        public void A_missing_currency_code_is_refused()
        {
            Assert.Throws<ArgumentException>(() => new CurrencyCode(null!));
        }

        [Fact]
        public void Currency_codes_compare_ordinally_and_hash_the_same_in_every_process()
        {
            Assert.Equal(new CurrencyCode("TRY"), new CurrencyCode("TRY"));
            Assert.NotEqual(new CurrencyCode("TRY"), new CurrencyCode("USD"));
            Assert.NotEqual(default, new CurrencyCode("AAA"));

            // The letters as a base-26 number: T = 19, R = 17, Y = 24.
            Assert.Equal((((19 * 26) + 17) * 26) + 24, new CurrencyCode("TRY").GetHashCode());
        }

        [Fact]
        public void Money_is_never_negative_and_always_in_a_named_currency()
        {
            Assert.Equal(199, new Money(Usd, 199).MinorUnits);
            Assert.Equal(0, new Money(Usd, 0).MinorUnits);
            Assert.Throws<ArgumentOutOfRangeException>(() => new Money(Usd, -1));
            Assert.Throws<ArgumentException>(() => new Money(default, 199));
        }

        [Fact]
        public void Money_compares_its_currency_and_its_amount()
        {
            Assert.Equal(new Money(Usd, 199), new Money(Usd, 199));
            Assert.NotEqual(new Money(Usd, 199), new Money(new CurrencyCode("TRY"), 199));
            Assert.NotEqual(new Money(Usd, 199), new Money(Usd, 200));
            Assert.Equal(new Money(Usd, 199).GetHashCode(), new Money(Usd, 199).GetHashCode());
            Assert.Equal("USD 199 minor units", new Money(Usd, 199).ToString());
        }

        [Theory]
        [InlineData("gold_600")]
        [InlineData("com.example.gold.600")]
        [InlineData("G")]
        [InlineData("!~")]
        public void A_product_id_is_printable_ascii_without_spaces(string id)
        {
            Assert.Equal(id, new ProductId(id).Value);
        }

        [Theory]
        [InlineData("")]
        [InlineData(" ")]
        [InlineData("gold 600")]
        [InlineData("gold\t600")]
        [InlineData("altın")]
        [InlineData("gold\u007f")]
        public void Any_other_product_id_is_refused(string id)
        {
            Assert.Throws<ArgumentException>(() => new ProductId(id));
        }

        [Fact]
        public void Product_ids_compare_ordinally_and_hash_the_same_in_every_process()
        {
            Assert.Equal(new ProductId("gold_600"), new ProductId("gold_600"));
            Assert.NotEqual(new ProductId("Gold_600"), new ProductId("gold_600"));

            // FNV-1a (32 bits) of "a".
            Assert.Equal(unchecked((int)0xe40c292cu), new ProductId("a").GetHashCode());
        }

        [Fact]
        public void A_gold_pack_names_its_product_holds_some_gold_and_costs_some_money()
        {
            var pack = new GoldPack(new ProductId("gold_600"), new Gold(600), new Money(Usd, 199));

            Assert.Equal(new ProductId("gold_600"), pack.Product);
            Assert.Equal(new Gold(600), pack.Contents);
            Assert.Equal(new Money(Usd, 199), pack.Price);
            Assert.Throws<ArgumentException>(() => new GoldPack(default, new Gold(600), new Money(Usd, 199)));
            Assert.Throws<ArgumentOutOfRangeException>(() => new GoldPack(new ProductId("gold_0"), new Gold(0), new Money(Usd, 199)));
            Assert.Throws<ArgumentOutOfRangeException>(() => new GoldPack(new ProductId("gold_free"), new Gold(600), new Money(Usd, 0)));
            Assert.Throws<ArgumentOutOfRangeException>(() => new GoldPack(new ProductId("gold_none"), new Gold(600), default));
        }
    }
}
