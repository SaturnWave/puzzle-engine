#nullable enable
using System.Globalization;
using NUnit.Framework;
using PuzzleCore;
using PuzzleCore.Play;

namespace SharedClient.Tests
{
    /// <summary>
    /// The game-session and UTC-day counters inside Unity, under the culture of the run: the rules the engine's .NET tests
    /// pin in full (tests/PuzzleCore.Tests/SharedClient), checked once more on Unity's compiler and runtime.
    /// </summary>
    public sealed class PlayCountersInUnityTests
    {
        private const int Day = 20_000;
        private const int ThirtyMinutes = PlayCounters.SessionEndsAfterBackgroundMinutes * 60;

        [Test]
        public void The_tests_run_under_the_culture_the_run_names()
        {
            Assert.That(CultureInfo.CurrentCulture.Name, Is.EqualTo(TestCulture.Requested));
            Assert.That(CultureInfo.CurrentUICulture.Name, Is.EqualTo(TestCulture.Requested));
        }

        [Test]
        public void A_session_ends_after_exactly_thirty_minutes_in_the_background()
        {
            PlayCounters away = PlayCounters.FirstLaunch(At(Day, 0)).FailScreenShown(At(Day, 10)).Backgrounded(At(Day, 1_000));

            PlayCounters soon = away.Foregrounded(At(Day, 1_000 + ThirtyMinutes - 1));
            PlayCounters late = away.Foregrounded(At(Day, 1_000 + ThirtyMinutes));

            Assert.That(soon.Session, Is.EqualTo(GameSessionNumber.First));
            Assert.That(soon.FailScreensThisSession, Is.EqualTo(new OfferCount(1)));
            Assert.That(late.Session, Is.EqualTo(new GameSessionNumber(2)));
            Assert.That(late.FailScreensThisSession, Is.EqualTo(new OfferCount(0)));
        }

        [Test]
        public void A_clock_that_went_back_never_ends_a_session()
        {
            PlayCounters away = PlayCounters.FirstLaunch(At(Day, 0)).Backgrounded(At(Day, 50_000));

            Assert.That(away.Foregrounded(At(Day, 10_000)).Session, Is.EqualTo(GameSessionNumber.First));
            Assert.That(away.Launched(At(Day, 10_000)).Session, Is.EqualTo(GameSessionNumber.First));
        }

        [Test]
        public void A_new_day_starts_its_ad_count_while_the_session_goes_on()
        {
            PlayCounters lateNight = PlayCounters.FirstLaunch(At(Day, 0)).RewardedAdWatched(At(Day, 86_399));

            PlayCounters nextDay = lateNight.RewardedAdWatched(At(Day + 1, 0));

            Assert.That(nextDay.RewardedAdsOnDay, Is.EqualTo(new AdCount(1)));
            Assert.That(nextDay.RewardedAdsThisSession, Is.EqualTo(new AdCount(2)));
            Assert.That(lateNight.AdCap(At(Day + 1, 0), FirstGame.Completed, new AdCount(0)),
                Is.EqualTo(new RewardedAdCapState(FirstGame: FirstGame.Completed, ThisAttempt: new AdCount(0), ThisSession: new AdCount(1), ThisUtcDay: new AdCount(0))));
        }

        [Test]
        public void Moments_and_days_print_without_the_culture()
        {
            Assert.That(new UtcInstant(1_796_000_000).ToString(), Is.EqualTo("1796000000 s UTC"));
            Assert.That(new UtcDay(20_786).ToString(), Is.EqualTo("UTC day 20786"));
            Assert.That(new GameSessionNumber(1_234_567).ToString(), Is.EqualTo("1234567"));
        }

        private static UtcInstant At(int day, int secondOfDay) => new UtcInstant((day * 86_400L) + secondOfDay);
    }
}
