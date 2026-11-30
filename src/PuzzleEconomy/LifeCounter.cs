using System;
using PuzzleCore;
using SharedClient;

namespace PuzzleEconomy
{
    /// <summary>
    /// A player's lives (Q102) at a moment: how many are held, and when the next comes back while fewer than the most are
    /// held. One comes back every refill, counted from the moment the held lives first fell below the most; at the most,
    /// none is on its way. Immutable: each change gives the counter after it.
    /// </summary>
    public sealed record LifeCounter
    {
        private LifeCounter(int held, Option<UtcInstant> nextAt)
        {
            Held = held;
            NextAt = nextAt;
        }

        public int Held { get; }

        /// <summary>When the next life comes back; None at the most.</summary>
        public Option<UtcInstant> NextAt { get; }

        /// <summary>The most lives, none on its way: how lives start once level 20 is won.</summary>
        public static LifeCounter Full(LivesRules rules) => new LifeCounter(rules.Max, Option.None<UtcInstant>());

        /// <summary>The counter at <paramref name="now"/>: every life whose time has come is back, up to the most.</summary>
        public LifeCounter At(UtcInstant now, LivesRules rules)
        {
            if (!NextAt.TryGet(out UtcInstant next) || now.UnixSeconds < next.UnixSeconds)
            {
                return this;
            }

            long refill = rules.Refill.Seconds;
            long back = 1 + (now.UnixSeconds - next.UnixSeconds) / refill;
            int held = (int)Math.Min(rules.Max, Held + back);
            return held == rules.Max
                ? Full(rules)
                : new LifeCounter(held, Option.Some(new UtcInstant(checked(next.UnixSeconds + back * refill))));
        }

        /// <summary>
        /// One life spent at <paramref name="now"/>, after the lives due by then are back; with none held, nothing changes.
        /// Spending from the most starts the refill.
        /// </summary>
        public LifeCounter Spent(UtcInstant now, LivesRules rules)
        {
            LifeCounter current = At(now, rules);
            if (current.Held == 0)
            {
                return current;
            }

            Option<UtcInstant> nextAt = current.Held == rules.Max
                ? Option.Some(new UtcInstant(checked(now.UnixSeconds + rules.Refill.Seconds)))
                : current.NextAt;
            return new LifeCounter(current.Held - 1, nextAt);
        }

        /// <summary>One more life, from a "+1 life" ad, never past the most; the refill keeps its time until the most is held.</summary>
        public LifeCounter PlusOne(LivesRules rules) =>
            Held + 1 >= rules.Max ? Full(rules) : new LifeCounter(Held + 1, NextAt);
    }
}
