using System;
using PuzzleMeta;

namespace PuzzleClient
{
    /// <summary>
    /// Whether the player owns Remove Ads, as the store's receipt says: bought, or restored on another device. A refund
    /// takes it back, so a refunded Remove Ads is NotOwned. Closed set.
    /// </summary>
    public enum RemoveAdsPurchase
    {
        NotOwned,
        Owned,
    }

    /// <summary>Whether interstitials are off for the player, and why (shared-design.md §7). Closed set.</summary>
    public enum AdEntitlement
    {
        /// <summary>Interstitials may show, within their rules.</summary>
        Standard,

        /// <summary>The player owns Remove Ads, which turns interstitials off completely (K8).</summary>
        AdsRemoved,

        /// <summary>The player's net spend has reached the price of Remove Ads, which switches it on by itself (K24).</summary>
        AdsRemovedBySpend,
    }

    /// <summary>
    /// What the Remove Ads entitlement is decided from: the store's receipt, and the player's net real-money spend (every
    /// purchase, less every refund) beside the price of Remove Ads, in one currency. The price is an input (Q43): it comes
    /// from the store. Counting a spend made in other currencies into the price's is the caller's work, part of K24's
    /// purchase side (Q43; Covered Lot P14 and P15). Build it with named arguments, as both amounts are Money.
    /// </summary>
    public sealed record RemoveAdsState
    {
        public RemoveAdsState(RemoveAdsPurchase purchase, Money netSpend, Money price)
        {
            if (netSpend.Currency != price.Currency)
            {
                throw new ArgumentException("The net spend is counted in the currency of the Remove Ads price.", nameof(netSpend));
            }

            if (price.MinorUnits == 0)
            {
                throw new ArgumentOutOfRangeException(nameof(price), price.MinorUnits, "Remove Ads costs some money.");
            }

            Purchase = purchase;
            NetSpend = netSpend;
            Price = price;
        }

        public RemoveAdsPurchase Purchase { get; }

        public Money NetSpend { get; }

        public Money Price { get; }
    }

    /// <summary>Remove Ads: owning it turns interstitials off (K8), and so does a net spend that reaches its price (K24).</summary>
    public static class RemoveAds
    {
        /// <summary>
        /// The player's entitlement. Owning Remove Ads removes interstitials; otherwise a net spend of at least its price
        /// removes them. A refund brings them back: a refunded Remove Ads is no longer owned, and a refunded purchase no
        /// longer counts in the net spend, so a refunded Remove Ads keeps interstitials off only while the rest of the
        /// spend still reaches its price. Decide it when a purchase, a restore or a refund lands, and keep the result for
        /// <see cref="Interstitials.After"/>: Remove Ads switches on by itself once the spend reaches its price (K24), so
        /// a later change of the store's price does not take it back. Only the value that leaves interstitials on,
        /// NotOwned, lets the spend decide, so a purchase value outside its set removes them.
        /// </summary>
        public static AdEntitlement EntitlementOf(RemoveAdsState state)
        {
            if (state.Purchase != RemoveAdsPurchase.NotOwned)
            {
                return AdEntitlement.AdsRemoved;
            }

            bool spendReachesPrice = state.NetSpend.MinorUnits >= state.Price.MinorUnits;
            return spendReachesPrice ? AdEntitlement.AdsRemovedBySpend : AdEntitlement.Standard;
        }
    }
}
