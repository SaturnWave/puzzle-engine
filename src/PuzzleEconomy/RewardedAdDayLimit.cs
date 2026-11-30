using System;
using PuzzleClient;
using PuzzleCore;

namespace PuzzleEconomy
{
    /// <summary>
    /// K24's rewarded-ad day limit N: once a player has watched this many rewarded ads in a UTC day, no interstitial shows
    /// for the rest of it (Q33; 3 to start). At least 1, since 0 would end every day's interstitials before the first. The
    /// rewarded ads' own cap is 5 a UTC day (Q4), so 6 and above never bind: the same as no limit.
    /// </summary>
    public readonly struct RewardedAdDayLimit : IEquatable<RewardedAdDayLimit>
    {
        public RewardedAdDayLimit(int ads)
        {
            if (ads < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(ads), ads, "The limit is at least one rewarded ad.");
            }

            Ads = ads;
        }

        /// <summary>The limit the shipped rule holds (<see cref="Interstitials.RewardedAdDayLimit"/>).</summary>
        public static RewardedAdDayLimit Shipped => new RewardedAdDayLimit(Interstitials.RewardedAdDayLimit);

        public int Ads { get; }

        /// <summary>
        /// The day's rewarded-ad count to hand <see cref="Interstitials.After"/>, so that the shipped rule, whose limit is
        /// its constant, decides as a limit of N would: from N ads on, a count at or above the constant (it skips for the
        /// rewarded-ad day limit); below N, a count below the constant (it does not). The rule reads this count for that one
        /// check only, so every other rule still runs as shipped; at the shipped limit the count passes unchanged.
        /// </summary>
        public AdCount AsTheRuleSees(AdCount watchedToday)
        {
            int shipped = Interstitials.RewardedAdDayLimit;
            int seen = watchedToday.Value >= Ads ? Math.Max(watchedToday.Value, shipped) : Math.Min(watchedToday.Value, shipped - 1);
            return new AdCount(seen);
        }

        public bool Equals(RewardedAdDayLimit other) => Ads == other.Ads;

        public override bool Equals(object? obj) => obj is RewardedAdDayLimit other && Equals(other);

        public override int GetHashCode() => Ads;

        public override string ToString() => Ads.ToString(System.Globalization.CultureInfo.InvariantCulture);

        public static bool operator ==(RewardedAdDayLimit left, RewardedAdDayLimit right) => left.Equals(right);

        public static bool operator !=(RewardedAdDayLimit left, RewardedAdDayLimit right) => !left.Equals(right);
    }
}
