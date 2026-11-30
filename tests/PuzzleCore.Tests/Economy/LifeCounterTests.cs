using PuzzleClient;
using PuzzleEconomy;
using SharedClient;
using Xunit;

namespace PuzzleCore.Tests.Economy
{
    /// <summary>Lives (Q102): spent one at a time, one back every refill from the moment the most was left, never below none.</summary>
    public sealed class LifeCounterTests
    {
        private static readonly LivesRules Rules = new LivesRules(max: 5, refill: Duration.FromMinutes(30), startWhenWon: new LevelNumber(20), lifeAdsPerDay: 3);

        [Fact]
        public void A_full_counter_holds_the_most_with_none_on_its_way()
        {
            LifeCounter full = LifeCounter.Full(Rules);

            Assert.Equal(5, full.Held);
            Assert.False(full.NextAt.HasValue);
            Assert.Equal(full, full.At(Minute(600), Rules));
        }

        [Fact]
        public void Spending_from_the_most_starts_the_refill_and_one_life_comes_back_each_refill()
        {
            LifeCounter spent = LifeCounter.Full(Rules).Spent(Minute(0), Rules).Spent(Minute(10), Rules);

            Assert.Equal((3, Minute(30)), (spent.Held, spent.NextAt.Or(default)));
            Assert.Equal(3, spent.At(Second(30 * 60 - 1), Rules).Held);
            Assert.Equal((4, Minute(60)), (spent.At(Minute(30), Rules).Held, spent.At(Minute(30), Rules).NextAt.Or(default)));
            Assert.Equal(4, spent.At(Second(60 * 60 - 1), Rules).Held);
            Assert.Equal(LifeCounter.Full(Rules), spent.At(Minute(60), Rules));
            Assert.Equal(LifeCounter.Full(Rules), spent.At(Minute(600), Rules));
        }

        [Fact]
        public void Lives_never_go_below_none_and_all_come_back_in_time()
        {
            LifeCounter none = LifeCounter.Full(Rules);
            for (int life = 0; life < 6; life++)
            {
                none = none.Spent(Minute(1), Rules);
            }

            Assert.Equal((0, Minute(31)), (none.Held, none.NextAt.Or(default)));
            Assert.Equal((3, Minute(121)), (none.At(Minute(91), Rules).Held, none.At(Minute(91), Rules).NextAt.Or(default)));
            Assert.Equal(LifeCounter.Full(Rules), none.At(Minute(151), Rules));
        }

        [Fact]
        public void Spending_after_some_came_back_counts_them_first()
        {
            LifeCounter two = LifeCounter.Full(Rules).Spent(Minute(0), Rules).Spent(Minute(0), Rules).Spent(Minute(0), Rules);

            LifeCounter later = two.Spent(Minute(45), Rules);

            // At minute 45 one life is back (3 held), then one goes: 2 held, the next still due at minute 60.
            Assert.Equal((2, Minute(60)), (later.Held, later.NextAt.Or(default)));
        }

        [Fact]
        public void A_life_ad_adds_one_keeps_the_refills_time_and_never_passes_the_most()
        {
            LifeCounter none = LifeCounter.Full(Rules);
            for (int life = 0; life < 5; life++)
            {
                none = none.Spent(Minute(0), Rules);
            }

            LifeCounter one = none.PlusOne(Rules);
            LifeCounter four = LifeCounter.Full(Rules).Spent(Minute(0), Rules);

            Assert.Equal((1, Minute(30)), (one.Held, one.NextAt.Or(default)));
            Assert.Equal(LifeCounter.Full(Rules), four.PlusOne(Rules));
        }

        private static UtcInstant Minute(long minute) => Second(minute * 60);

        private static UtcInstant Second(long second) => new UtcInstant(1_000_000 + second);
    }
}
