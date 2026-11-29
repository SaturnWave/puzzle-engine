using System;
using PuzzleCore.Play;
using SharedClient;
using Xunit;

namespace PuzzleCore.Tests.SharedClient
{
    /// <summary>
    /// The shared client package's game-session and UTC-day counters (Q4, Q44): a game session ends after 30 minutes in
    /// the background, a day rolls over at 00:00 UTC, and a clock that went back never counts as time away.
    /// </summary>
    public sealed class PlayCountersTests
    {
        private const int Day = 20_000;
        private const int ThirtyMinutes = 30 * 60;

        [Fact]
        public void The_first_launch_starts_the_first_session_in_the_foreground_with_nothing_counted()
        {
            PlayCounters counters = PlayCounters.FirstLaunch(At(Day, 100));

            Assert.Equal(GameSessionNumber.First, counters.Session);
            Assert.Equal(Option.None<UtcInstant>(), counters.BackgroundSince);
            Assert.Equal(At(Day, 100), counters.LastEventAt);
            Assert.Equal(new OfferCount(0), counters.FailScreensThisSession);
            Assert.Equal(new AdCount(0), counters.RewardedAdsThisSession);
            Assert.Equal(new DayAdCount(new UtcDay(Day), new AdCount(0)), counters.RewardedAdsOfDay);
        }

        [Fact]
        public void A_session_ends_after_exactly_thirty_minutes_in_the_background()
        {
            Assert.Equal(30, PlayCounters.SessionEndsAfterBackgroundMinutes);
            PlayCounters away = Counted(fails: 2, ads: 1).Backgrounded(At(Day, 1_000));

            PlayCounters soon = away.Foregrounded(At(Day, 1_000 + ThirtyMinutes - 1));
            PlayCounters late = away.Foregrounded(At(Day, 1_000 + ThirtyMinutes));

            Assert.Equal(GameSessionNumber.First, soon.Session);
            Assert.Equal(new OfferCount(2), soon.FailScreensThisSession);
            Assert.Equal(new AdCount(1), soon.RewardedAdsThisSession);
            Assert.Equal(new GameSessionNumber(2), late.Session);
            Assert.Equal(new OfferCount(0), late.FailScreensThisSession);
            Assert.Equal(new AdCount(0), late.RewardedAdsThisSession);
        }

        [Fact]
        public void A_new_session_keeps_the_days_ads_and_is_back_in_the_foreground()
        {
            PlayCounters late = Counted(fails: 3, ads: 2).Backgrounded(At(Day, 1_000)).Foregrounded(At(Day, 9_000));

            Assert.Equal(new GameSessionNumber(2), late.Session);
            Assert.Equal(new DayAdCount(new UtcDay(Day), new AdCount(2)), late.RewardedAdsOfDay);
            Assert.Equal(Option.None<UtcInstant>(), late.BackgroundSince);
            Assert.Equal(At(Day, 9_000), late.LastEventAt);
        }

        [Fact]
        public void The_time_away_runs_from_the_first_move_to_the_background()
        {
            PlayCounters away = Counted(fails: 1, ads: 0).Backgrounded(At(Day, 1_000)).Backgrounded(At(Day, 2_000));

            Assert.Equal(Option.Some(At(Day, 1_000)), away.BackgroundSince);
            Assert.Equal(At(Day, 2_000), away.LastEventAt);
            Assert.Equal(new GameSessionNumber(2), away.Foregrounded(At(Day, 1_000 + ThirtyMinutes)).Session);
        }

        [Fact]
        public void A_foreground_event_while_in_the_foreground_never_starts_a_session()
        {
            PlayCounters counters = Counted(fails: 2, ads: 1);

            PlayCounters later = counters.Foregrounded(At(Day, 80_000));

            Assert.Equal(GameSessionNumber.First, later.Session);
            Assert.Equal(new OfferCount(2), later.FailScreensThisSession);
            Assert.Equal(new AdCount(1), later.RewardedAdsThisSession);
            Assert.Equal(At(Day, 80_000), later.LastEventAt);
            Assert.Equal(Option.None<UtcInstant>(), later.BackgroundSince);
        }

        [Fact]
        public void A_launch_counts_the_time_away_from_the_move_to_the_background()
        {
            PlayCounters away = Counted(fails: 1, ads: 1).Backgrounded(At(Day, 1_000)).FailScreenShown(At(Day, 1_500));

            PlayCounters soon = away.Launched(At(Day, 1_000 + ThirtyMinutes - 1));
            PlayCounters late = away.Launched(At(Day, 1_000 + ThirtyMinutes));

            Assert.Equal(GameSessionNumber.First, soon.Session);
            Assert.Equal(new OfferCount(2), soon.FailScreensThisSession);
            Assert.Equal(Option.None<UtcInstant>(), soon.BackgroundSince);
            Assert.Equal(new GameSessionNumber(2), late.Session);
            Assert.Equal(Option.None<UtcInstant>(), late.BackgroundSince);
        }

        [Fact]
        public void A_launch_after_an_end_without_the_background_counts_from_the_last_event()
        {
            PlayCounters crashed = Counted(fails: 1, ads: 1).FailScreenShown(At(Day, 5_000));

            Assert.Equal(new OfferCount(2), crashed.Launched(At(Day, 5_000 + ThirtyMinutes - 1)).FailScreensThisSession);
            Assert.Equal(new GameSessionNumber(2), crashed.Launched(At(Day, 5_000 + ThirtyMinutes)).Session);
        }

        [Fact]
        public void A_clock_that_went_back_never_counts_as_time_away()
        {
            PlayCounters away = Counted(fails: 2, ads: 1).Backgrounded(At(Day, 50_000));

            PlayCounters back = away.Foregrounded(At(Day, 10_000));

            Assert.Equal(GameSessionNumber.First, back.Session);
            Assert.Equal(new OfferCount(2), back.FailScreensThisSession);
            Assert.Equal(At(Day, 10_000), back.LastEventAt);
            Assert.Equal(GameSessionNumber.First, away.Launched(At(Day, 10_000)).Session);
        }

        [Fact]
        public void Each_fail_screen_counts_for_the_session_alone()
        {
            PlayCounters counters = PlayCounters.FirstLaunch(At(Day, 0)).FailScreenShown(At(Day, 10)).FailScreenShown(At(Day, 20));

            Assert.Equal(new OfferCount(2), counters.FailScreensThisSession);
            Assert.Equal(new AdCount(0), counters.RewardedAdsThisSession);
            Assert.Equal(new AdCount(0), counters.RewardedAdsOfDay.Ads);
            Assert.Equal(At(Day, 20), counters.LastEventAt);
        }

        [Fact]
        public void Each_rewarded_ad_counts_for_the_session_and_for_the_day()
        {
            PlayCounters counters = PlayCounters.FirstLaunch(At(Day, 0)).RewardedAdWatched(At(Day, 10)).RewardedAdWatched(At(Day, 20));

            Assert.Equal(new AdCount(2), counters.RewardedAdsThisSession);
            Assert.Equal(new DayAdCount(new UtcDay(Day), new AdCount(2)), counters.RewardedAdsOfDay);
            Assert.Equal(new OfferCount(0), counters.FailScreensThisSession);
            Assert.Equal(At(Day, 20), counters.LastEventAt);
        }

        [Fact]
        public void Counting_events_in_the_background_keep_the_moment_it_went_there()
        {
            PlayCounters away = PlayCounters.FirstLaunch(At(Day, 0)).Backgrounded(At(Day, 100));

            PlayCounters counted = away.RewardedAdWatched(At(Day, 200)).FailScreenShown(At(Day, 300));

            Assert.Equal(Option.Some(At(Day, 100)), away.BackgroundSince);
            Assert.Equal(At(Day, 100), away.LastEventAt);
            Assert.Equal(Option.Some(At(Day, 100)), counted.BackgroundSince);
            Assert.Equal(At(Day, 300), counted.LastEventAt);
            Assert.Equal(new GameSessionNumber(2), counted.Foregrounded(At(Day, 100 + ThirtyMinutes)).Session);
        }

        [Fact]
        public void A_new_day_starts_its_ad_count_at_zero_and_the_session_goes_on()
        {
            PlayCounters lateNight = Counted(fails: 1, ads: 2).FailScreenShown(At(Day, 86_399));

            PlayCounters nextDay = lateNight.RewardedAdWatched(At(Day + 1, 0));

            Assert.Equal(new DayAdCount(new UtcDay(Day + 1), new AdCount(1)), nextDay.RewardedAdsOfDay);
            Assert.Equal(new AdCount(3), nextDay.RewardedAdsThisSession);
            Assert.Equal(new OfferCount(2), nextDay.FailScreensThisSession);
            Assert.Equal(GameSessionNumber.First, nextDay.Session);
        }

        [Fact]
        public void Any_event_on_another_day_starts_that_days_count()
        {
            PlayCounters counters = Counted(fails: 0, ads: 2);

            var nextDayStarted = new DayAdCount(new UtcDay(Day + 1), new AdCount(0));
            Assert.Equal(nextDayStarted, counters.FailScreenShown(At(Day + 1, 5)).RewardedAdsOfDay);
            Assert.Equal(nextDayStarted, counters.Backgrounded(At(Day + 1, 5)).RewardedAdsOfDay);
            Assert.Equal(nextDayStarted, counters.Foregrounded(At(Day + 1, 5)).RewardedAdsOfDay);
            Assert.Equal(nextDayStarted, counters.Launched(At(Day + 1, 5)).RewardedAdsOfDay);
            Assert.Equal(new DayAdCount(new UtcDay(Day), new AdCount(2)), counters.FailScreenShown(At(Day, 86_399)).RewardedAdsOfDay);
        }

        [Fact]
        public void A_clock_set_back_to_an_earlier_day_starts_that_days_count()
        {
            PlayCounters counters = Counted(fails: 0, ads: 2);

            PlayCounters earlier = counters.RewardedAdWatched(At(Day - 1, 500));

            Assert.Equal(new DayAdCount(new UtcDay(Day - 1), new AdCount(1)), earlier.RewardedAdsOfDay);
            Assert.Equal(new AdCount(3), earlier.RewardedAdsThisSession);
        }

        [Fact]
        public void A_days_ads_read_zero_on_any_other_day()
        {
            var count = new DayAdCount(new UtcDay(Day), new AdCount(2));

            Assert.Equal(new AdCount(2), count.On(new UtcDay(Day)));
            Assert.Equal(new AdCount(0), count.On(new UtcDay(Day + 1)));
            Assert.Equal(new AdCount(0), count.On(new UtcDay(Day - 1)));
            Assert.Equal(new UtcDay(Day), count.Day);
            Assert.Equal("2 on UTC day 20000", count.ToString());
            Assert.True(count == new DayAdCount(new UtcDay(Day), new AdCount(2)));
            Assert.True(count != new DayAdCount(new UtcDay(Day + 1), new AdCount(2)));
            Assert.True(count != new DayAdCount(new UtcDay(Day), new AdCount(3)));
        }

        [Fact]
        public void A_short_time_away_keeps_the_days_ads_and_one_across_midnight_starts_the_next_days()
        {
            PlayCounters lateEvening = Counted(fails: 0, ads: 2).Backgrounded(At(Day, 85_800));

            PlayCounters sameDay = Counted(fails: 0, ads: 2).Backgrounded(At(Day, 1_000)).Foregrounded(At(Day, 1_600));
            PlayCounters pastMidnight = lateEvening.Foregrounded(At(Day + 1, 600));
            PlayCounters launchedPastMidnight = lateEvening.Launched(At(Day + 1, 600));

            Assert.Equal(GameSessionNumber.First, sameDay.Session);
            Assert.Equal(new DayAdCount(new UtcDay(Day), new AdCount(2)), sameDay.RewardedAdsOfDay);
            Assert.Equal(GameSessionNumber.First, pastMidnight.Session);
            Assert.Equal(new AdCount(2), pastMidnight.RewardedAdsThisSession);
            Assert.Equal(new DayAdCount(new UtcDay(Day + 1), new AdCount(0)), pastMidnight.RewardedAdsOfDay);
            Assert.Equal(GameSessionNumber.First, launchedPastMidnight.Session);
            Assert.Equal(new DayAdCount(new UtcDay(Day + 1), new AdCount(0)), launchedPastMidnight.RewardedAdsOfDay);
        }

        [Fact]
        public void The_ad_cap_takes_the_sessions_ads_and_the_ads_of_the_day_of_its_moment()
        {
            PlayCounters counters = Counted(fails: 1, ads: 2);

            Assert.Equal(
                new RewardedAdCapState(FirstGame: FirstGame.Completed, ThisAttempt: new AdCount(1), ThisSession: new AdCount(2), ThisUtcDay: new AdCount(2)),
                counters.AdCap(At(Day, 5_000), FirstGame.Completed, new AdCount(1)));
            Assert.Equal(
                new RewardedAdCapState(FirstGame: FirstGame.InProgress, ThisAttempt: new AdCount(0), ThisSession: new AdCount(2), ThisUtcDay: new AdCount(0)),
                counters.AdCap(At(Day + 1, 10), FirstGame.InProgress, new AdCount(0)));
        }

        [Fact]
        public void A_new_session_opens_the_session_cap_again_while_the_day_cap_holds()
        {
            PlayCounters firstSession = Watched(PlayCounters.FirstLaunch(At(Day, 0)), ads: 2, from: 10);
            Assert.False(Cap(firstSession, At(Day, 100)).AllowsOneMore);

            PlayCounters thirdSession = NewSession(Watched(NewSession(firstSession, at: 1_000), ads: 2, from: 5_000), at: 10_000);
            Assert.Equal(new GameSessionNumber(3), thirdSession.Session);
            Assert.True(Cap(thirdSession, At(Day, 12_000)).AllowsOneMore);

            PlayCounters fifthAdOfTheDay = Watched(thirdSession, ads: 1, from: 13_000);
            Assert.Equal(new AdCount(RewardedAdCapState.PerUtcDay), fifthAdOfTheDay.RewardedAdsOfDay.Ads);
            Assert.False(Cap(fifthAdOfTheDay, At(Day, 14_000)).AllowsOneMore);
            Assert.False(Cap(NewSession(fifthAdOfTheDay, at: 20_000), At(Day, 25_000)).AllowsOneMore);
            Assert.True(Cap(fifthAdOfTheDay, At(Day + 1, 0)).AllowsOneMore);
        }

        [Fact]
        public void Restored_counts_are_the_counts_that_were_saved()
        {
            PlayCounters saved = Watched(NewSession(Counted(fails: 3, ads: 2), at: 1_000), ads: 1, from: 5_000).Backgrounded(At(Day, 6_000));
            Assert.Equal(new AdCount(1), saved.RewardedAdsThisSession);
            Assert.Equal(new AdCount(3), saved.RewardedAdsOfDay.Ads);

            PlayCounters restored = PlayCounters.Restore(
                session: saved.Session,
                backgroundSince: saved.BackgroundSince,
                lastEventAt: saved.LastEventAt,
                failScreensThisSession: saved.FailScreensThisSession,
                rewardedAdsThisSession: saved.RewardedAdsThisSession,
                rewardedAdsOfDay: saved.RewardedAdsOfDay);

            AssertSame(saved, restored);
            AssertSame(saved.Launched(At(Day, 6_100)), restored.Launched(At(Day, 6_100)));
            AssertSame(saved.Launched(At(Day + 1, 0)), restored.Launched(At(Day + 1, 0)));
        }

        [Fact]
        public void Session_numbers_start_at_one_and_count_up()
        {
            Assert.Equal(1, GameSessionNumber.First.Value);
            Assert.Equal(new GameSessionNumber(3), new GameSessionNumber(2).Next);
            Assert.Equal("7", new GameSessionNumber(7).ToString());
            Assert.Throws<ArgumentOutOfRangeException>(() => new GameSessionNumber(0));
            Assert.Throws<OverflowException>(() => new GameSessionNumber(int.MaxValue).Next);
        }

        /// <summary>The counts after a first launch at (Day, 0) and the given fail screens, then rewarded ads, early in the day.</summary>
        private static PlayCounters Counted(int fails, int ads)
        {
            PlayCounters counters = PlayCounters.FirstLaunch(At(Day, 0));
            for (int fail = 0; fail < fails; fail++)
            {
                counters = counters.FailScreenShown(At(Day, 10 + fail));
            }

            for (int ad = 0; ad < ads; ad++)
            {
                counters = counters.RewardedAdWatched(At(Day, 100 + ad));
            }

            return counters;
        }

        /// <summary>The given rewarded ads, one a second from <paramref name="from"/> on <see cref="Day"/>.</summary>
        private static PlayCounters Watched(PlayCounters counters, int ads, int from)
        {
            for (int ad = 0; ad < ads; ad++)
            {
                counters = counters.RewardedAdWatched(At(Day, from + ad));
            }

            return counters;
        }

        /// <summary>Thirty minutes in the background from <paramref name="at"/> on <see cref="Day"/>, then back in front.</summary>
        private static PlayCounters NewSession(PlayCounters counters, int at) =>
            counters.Backgrounded(At(Day, at)).Foregrounded(At(Day, at + ThirtyMinutes));

        private static RewardedAdCapState Cap(PlayCounters counters, UtcInstant now) => counters.AdCap(now, FirstGame.Completed, new AdCount(0));

        private static UtcInstant At(int day, int secondOfDay) => new((day * 86_400L) + secondOfDay);

        private static void AssertSame(PlayCounters expected, PlayCounters actual)
        {
            Assert.Equal(expected.Session, actual.Session);
            Assert.Equal(expected.BackgroundSince, actual.BackgroundSince);
            Assert.Equal(expected.LastEventAt, actual.LastEventAt);
            Assert.Equal(expected.FailScreensThisSession, actual.FailScreensThisSession);
            Assert.Equal(expected.RewardedAdsThisSession, actual.RewardedAdsThisSession);
            Assert.Equal(expected.RewardedAdsOfDay, actual.RewardedAdsOfDay);
        }
    }
}
