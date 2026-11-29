#nullable enable
using PuzzleCore;
using PuzzleCore.Play;

namespace SharedClient
{
    /// <summary>
    /// The game-session and UTC-day counts that the fail offer reads (Q4, Q44), kept on the device: the fail screens and
    /// the rewarded ads of the game session, and the rewarded ads of the UTC day.
    /// <list type="bullet">
    /// <item>A game session runs from the app's foreground until the app has been in the background for 30 minutes (Q44).
    /// A clock that went back never counts as time away, so it never ends a session.</item>
    /// <item>A day is the UTC day, which rolls over at 00:00 UTC (E1). An event on another day than the counted one starts
    /// that day's count at zero, also when the clock went back: a device whose clock was wrong and is set right is not held
    /// to the wrong day's count.</item>
    /// </list>
    /// Immutable: each event gives the counts after it. The game keeps the latest, saves its properties, and gives them
    /// back to <see cref="Restore"/> when the app starts again. The moments come from the game, which reads the clock; the
    /// package never does.
    /// </summary>
    public sealed class PlayCounters
    {
        /// <summary>A game session ends once the app has been in the background this many minutes (Q44).</summary>
        public const int SessionEndsAfterBackgroundMinutes = 30;

        private const long SessionEndsAfterBackgroundSeconds = SessionEndsAfterBackgroundMinutes * 60L;

        private static readonly OfferCount NoFailScreens = new OfferCount(0);
        private static readonly AdCount NoAds = new AdCount(0);

        private PlayCounters(
            GameSessionNumber session,
            Option<UtcInstant> backgroundSince,
            UtcInstant lastEventAt,
            OfferCount failScreensThisSession,
            AdCount rewardedAdsThisSession,
            AdCount rewardedAdsOnDay)
        {
            Session = session;
            BackgroundSince = backgroundSince;
            LastEventAt = lastEventAt;
            FailScreensThisSession = failScreensThisSession;
            RewardedAdsThisSession = rewardedAdsThisSession;
            RewardedAdsOnDay = rewardedAdsOnDay;
        }

        /// <summary>The game session the session counts belong to.</summary>
        public GameSessionNumber Session { get; }

        /// <summary>None while the app is in the foreground; otherwise the moment it went to the background.</summary>
        public Option<UtcInstant> BackgroundSince { get; }

        /// <summary>The moment of the most recent event, as the clock gave it.</summary>
        public UtcInstant LastEventAt { get; }

        /// <summary>The UTC day of the most recent event: the day <see cref="RewardedAdsOnDay"/> counts.</summary>
        public UtcDay Day => LastEventAt.Day;

        /// <summary>Fail screens shown in this game session. Each one counts toward <see cref="FailOffer.ScreensPerSession"/>.</summary>
        public OfferCount FailScreensThisSession { get; }

        /// <summary>Rewarded ads watched in this game session.</summary>
        public AdCount RewardedAdsThisSession { get; }

        /// <summary>Rewarded ads watched on <see cref="Day"/>. <see cref="RewardedAdsOn"/> reads the count of any day.</summary>
        public AdCount RewardedAdsOnDay { get; }

        /// <summary>The counts at the app's first launch on this device: the first game session, in the foreground, with nothing counted.</summary>
        public static PlayCounters FirstLaunch(UtcInstant at) =>
            new PlayCounters(GameSessionNumber.First, Option.None<UtcInstant>(), at, NoFailScreens, NoAds, NoAds);

        /// <summary>
        /// The counts as the game saved them, given back when the app starts again; then call <see cref="Launched"/>. Pass
        /// the saved properties with named arguments, as several share a type. Every combination of them can be saved.
        /// </summary>
        public static PlayCounters Restore(
            GameSessionNumber session,
            Option<UtcInstant> backgroundSince,
            UtcInstant lastEventAt,
            OfferCount failScreensThisSession,
            AdCount rewardedAdsThisSession,
            AdCount rewardedAdsOnDay) =>
            new PlayCounters(session, backgroundSince, lastEventAt, failScreensThisSession, rewardedAdsThisSession, rewardedAdsOnDay);

        /// <summary>
        /// The app's process started again, with the counts it saved. The time away runs from the moment the app went to
        /// the background or, when it ended without going there (it was stopped or it crashed), from its last event. A new
        /// game session starts when that time is 30 minutes or more. The app is then in the foreground.
        /// </summary>
        public PlayCounters Launched(UtcInstant at) => Resumed(BackgroundSince.Or(LastEventAt), at);

        /// <summary>
        /// The app came back to the foreground. A new game session starts when it was in the background 30 minutes or
        /// more. Already in the foreground, only the moment and the day move on.
        /// </summary>
        public PlayCounters Foregrounded(UtcInstant at) =>
            BackgroundSince.TryGet(out UtcInstant since) ? Resumed(since, at) : MovedTo(at);

        /// <summary>The app went to the background. Already there, it keeps the moment it first went.</summary>
        public PlayCounters Backgrounded(UtcInstant at)
        {
            PlayCounters moved = MovedTo(at);
            return BackgroundSince.HasValue
                ? moved
                : new PlayCounters(moved.Session, Option.Some(at), moved.LastEventAt, moved.FailScreensThisSession, moved.RewardedAdsThisSession, moved.RewardedAdsOnDay);
        }

        /// <summary>A fail screen was shown. It counts toward the session's screens even with no paid option on it.</summary>
        public PlayCounters FailScreenShown(UtcInstant at)
        {
            PlayCounters moved = MovedTo(at);
            return new PlayCounters(
                moved.Session,
                moved.BackgroundSince,
                moved.LastEventAt,
                new OfferCount(checked(moved.FailScreensThisSession.Value + 1)),
                moved.RewardedAdsThisSession,
                moved.RewardedAdsOnDay);
        }

        /// <summary>The player watched a rewarded ad through to its reward. It counts for the game session and for the day.</summary>
        public PlayCounters RewardedAdWatched(UtcInstant at)
        {
            PlayCounters moved = MovedTo(at);
            return new PlayCounters(
                moved.Session,
                moved.BackgroundSince,
                moved.LastEventAt,
                moved.FailScreensThisSession,
                new AdCount(checked(moved.RewardedAdsThisSession.Value + 1)),
                new AdCount(checked(moved.RewardedAdsOnDay.Value + 1)));
        }

        /// <summary>The rewarded ads watched on <paramref name="day"/>: the count of <see cref="Day"/>, and zero on any other day.</summary>
        public AdCount RewardedAdsOn(UtcDay day) => day == Day ? RewardedAdsOnDay : NoAds;

        /// <summary>
        /// The rewarded-ad caps of an offer at <paramref name="now"/>: this game session's ads, and the ads of the UTC day
        /// <paramref name="now"/> falls on. The game passes whether the player's first game is completed (K24) and the
        /// ads of the attempt, which the attempt keeps.
        /// </summary>
        public RewardedAdCapState AdCap(UtcInstant now, FirstGame firstGame, AdCount thisAttempt) =>
            new RewardedAdCapState(
                FirstGame: firstGame,
                ThisAttempt: thisAttempt,
                ThisSession: RewardedAdsThisSession,
                ThisUtcDay: RewardedAdsOn(now.Day));

        /// <summary>The counts at <paramref name="at"/>: the latest moment, and a count starting at zero on another day.</summary>
        private PlayCounters MovedTo(UtcInstant at)
        {
            AdCount adsOnDay = at.Day == Day ? RewardedAdsOnDay : NoAds;
            return new PlayCounters(Session, BackgroundSince, at, FailScreensThisSession, RewardedAdsThisSession, adsOnDay);
        }

        /// <summary>Back in the foreground at <paramref name="at"/> after being away since <paramref name="since"/>.</summary>
        private PlayCounters Resumed(UtcInstant since, UtcInstant at)
        {
            PlayCounters moved = MovedTo(at);
            bool sessionEnded = at.SecondsSince(since) >= SessionEndsAfterBackgroundSeconds;
            return sessionEnded
                ? new PlayCounters(moved.Session.Next, Option.None<UtcInstant>(), moved.LastEventAt, NoFailScreens, NoAds, moved.RewardedAdsOnDay)
                : new PlayCounters(moved.Session, Option.None<UtcInstant>(), moved.LastEventAt, moved.FailScreensThisSession, moved.RewardedAdsThisSession, moved.RewardedAdsOnDay);
        }
    }
}
