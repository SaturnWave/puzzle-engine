using System;
using System.Globalization;
using PuzzleCore.Randomness;

namespace PuzzleEconomy
{
    /// <summary>What one of a simulated player's day's random streams decides. Closed set; the names key the streams, so they are fixed.</summary>
    public enum EconomyPurpose
    {
        /// <summary>Whether the day is played, its game sessions and their starts and lengths.</summary>
        Days,

        /// <summary>The campaign's attempts: their outcomes, stars, near misses, rewinds and the player's choices.</summary>
        Play,

        /// <summary>The Daily Lot's attempts.</summary>
        Daily,

        /// <summary>The shop: purchases and skins.</summary>
        Shop,
    }

    /// <summary>
    /// The economy simulator's random streams: one per player, UTC day and purpose, so that a change in one day or one purpose
    /// never shifts the draws of another, and two settings compared on one seed start every player's every day from the
    /// same numbers (common random numbers). A stream is derived as <see cref="SeedDerivation.Stream"/> derives one, from the key text
    /// "Economy|{profile}:{player}:{day}:{purpose}" (invariant numbers, the purpose's fixed name), which no level stream
    /// uses; PuzzleCore's stream keys stay as they are.
    /// </summary>
    public static class EconomyStreams
    {
        public static Pcg32 For(Seed seed, string profile, int player, int day, EconomyPurpose purpose)
        {
            if (player < 0 || day < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(player), player, "Players and days are counted from 0.");
            }

            string key = string.Concat(
                "Economy|", profile, ":", player.ToString(CultureInfo.InvariantCulture), ":", day.ToString(CultureInfo.InvariantCulture), ":", NameOf(purpose));
            ulong mixer = seed.Value ^ SeedDerivation.Fnv1a64(key);
            ulong initialState = SeedDerivation.SplitMix64(ref mixer);
            ulong sequence = SeedDerivation.SplitMix64(ref mixer);
            return Pcg32.Seeded(initialState, sequence);
        }

        /// <summary>The fixed name of each purpose, part of the stream key.</summary>
        public static string NameOf(EconomyPurpose purpose) => purpose switch
        {
            EconomyPurpose.Days => "Days",
            EconomyPurpose.Play => "Play",
            EconomyPurpose.Daily => "Daily",
            EconomyPurpose.Shop => "Shop",
            _ => throw new ArgumentOutOfRangeException(nameof(purpose), purpose, "Unknown economy purpose."),
        };
    }
}
