using System;
using PuzzleClient;
using PuzzleMeta;
using Xunit;

namespace PuzzleCore.Tests.Client
{
    /// <summary>
    /// The Remove Ads entitlement (shared-design.md §7): owning it removes interstitials (K8), a net spend that reaches its
    /// price removes them too, and a refund brings them back (K24).
    /// </summary>
    public sealed class RemoveAdsTests
    {
        private static readonly CurrencyCode Usd = new CurrencyCode("USD");

        /// <summary>An example Remove Ads price; the real one is an input from the store (Q43).</summary>
        private const long Price = 399;

        [Theory]
        [InlineData(RemoveAdsPurchase.NotOwned, 0, AdEntitlement.Standard)]
        [InlineData(RemoveAdsPurchase.NotOwned, Price - 1, AdEntitlement.Standard)]
        [InlineData(RemoveAdsPurchase.NotOwned, Price, AdEntitlement.AdsRemovedBySpend)]
        [InlineData(RemoveAdsPurchase.NotOwned, 1999, AdEntitlement.AdsRemovedBySpend)]
        [InlineData(RemoveAdsPurchase.Owned, 0, AdEntitlement.AdsRemoved)]
        [InlineData(RemoveAdsPurchase.Owned, Price, AdEntitlement.AdsRemoved)]
        public void Owning_remove_ads_or_a_net_spend_of_its_price_removes_interstitials(RemoveAdsPurchase purchase, long netSpend, AdEntitlement expected)
        {
            Assert.Equal(expected, RemoveAds.EntitlementOf(State(purchase, netSpend)));
        }

        [Fact]
        public void A_refund_of_remove_ads_brings_the_interstitials_back()
        {
            Assert.Equal(AdEntitlement.AdsRemoved, RemoveAds.EntitlementOf(State(RemoveAdsPurchase.Owned, netSpend: Price)));

            Assert.Equal(AdEntitlement.Standard, RemoveAds.EntitlementOf(State(RemoveAdsPurchase.NotOwned, netSpend: 0)));
        }

        [Fact]
        public void A_refunded_remove_ads_keeps_interstitials_off_while_the_rest_of_the_spend_reaches_its_price()
        {
            // Remove Ads bought, then a $4.99 gold pack; Remove Ads refunded: the $4.99 left still reaches the $3.99 price.
            Assert.Equal(AdEntitlement.AdsRemoved, RemoveAds.EntitlementOf(State(RemoveAdsPurchase.Owned, netSpend: Price + 499)));

            Assert.Equal(AdEntitlement.AdsRemovedBySpend, RemoveAds.EntitlementOf(State(RemoveAdsPurchase.NotOwned, netSpend: 499)));
        }

        [Fact]
        public void A_purchase_value_outside_its_set_removes_interstitials()
        {
            // A C# enum is not closed at run time, so a client can pass a cast or a corrupt saved value: it must not show ads.
            Assert.Equal(AdEntitlement.AdsRemoved, RemoveAds.EntitlementOf(State((RemoveAdsPurchase)99, netSpend: 0)));
        }

        [Fact]
        public void A_refund_that_takes_the_net_spend_below_the_price_brings_the_interstitials_back()
        {
            // A $4.99 gold pack reaches the price; refunded, it leaves a $1.99 pack, which does not.
            Assert.Equal(AdEntitlement.AdsRemovedBySpend, RemoveAds.EntitlementOf(State(RemoveAdsPurchase.NotOwned, netSpend: 199 + 499)));

            Assert.Equal(AdEntitlement.Standard, RemoveAds.EntitlementOf(State(RemoveAdsPurchase.NotOwned, netSpend: 199)));
        }

        [Fact]
        public void The_net_spend_is_counted_in_the_currency_of_the_price()
        {
            Assert.Throws<ArgumentException>(() => new RemoveAdsState(
                purchase: RemoveAdsPurchase.NotOwned, netSpend: new Money(new CurrencyCode("TRY"), 39999), price: new Money(Usd, Price)));
        }

        [Fact]
        public void Remove_ads_costs_some_money()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new RemoveAdsState(
                purchase: RemoveAdsPurchase.NotOwned, netSpend: new Money(Usd, 0), price: new Money(Usd, 0)));
        }

        private static RemoveAdsState State(RemoveAdsPurchase purchase, long netSpend) =>
            new RemoveAdsState(purchase: purchase, netSpend: new Money(Usd, netSpend), price: new Money(Usd, Price));
    }
}
