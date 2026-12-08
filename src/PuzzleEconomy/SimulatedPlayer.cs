using System;
using System.Collections.Generic;
using System.Linq;
using PuzzleClient;
using PuzzleCore;
using PuzzleCore.Play;
using PuzzleCore.Randomness;
using PuzzleCore.Records;
using PuzzleCore.Rules;
using PuzzleCore.Search;
using PuzzleMeta;
using SharedClient;

namespace PuzzleEconomy
{
    /// <summary>
    /// One simulated player through its UTC days: its sessions, the campaign's attempts with the fail screen, lives, Insight,
    /// the Daily Lot, interstitials and the shop, counted in a <see cref="PlayerTally"/>. Every rule the games already hold
    /// is played through that code: the fail offer (<see cref="FailOffer.Eligible"/>), the game-session and UTC-day counts
    /// with the rewarded-ad caps (<see cref="PlayCounters"/>), the interstitials (<see cref="Interstitials.After"/>, with K24's
    /// N applied by <see cref="RewardedAdDayLimit"/>) and Remove Ads (<see cref="RemoveAds.EntitlementOf"/>). Lives, Insight
    /// charges, the daily, the streak and the shop follow P14's design (docs/grilling/p14/design.md), with the readings the
    /// simulator makes written where it makes them. Each day has its own streams (<see cref="EconomyStreams"/>): the day's
    /// plan takes a fixed count of numbers from its stream, each session a fixed count from the daily's and the shop's, and
    /// each attempt a fixed count from the campaign's. So two settings compared on one seed see the same day plans, and the
    /// same attempts until their paths part within a day (a quit, a block or the campaign's end moves the later sessions'
    /// numbers); the next day starts afresh.
    /// </summary>
    internal sealed class SimulatedPlayer
    {
        /// <summary>
        /// At most this many fail screens and rescues in one attempt: when the last rescue fails too, the attempt ends. This is
        /// a limit of the model only, as the game caps no rescues within an attempt (Q123, reading 8).
        /// </summary>
        internal const int FailRoundsPerAttempt = 3;

        private const int SecondsPerDay = 24 * 60 * 60;
        private static readonly Duration FailScreenTime = new Duration(10);
        private static readonly Duration RewardedAdTime = new Duration(30);
        private static readonly Duration InterstitialTime = new Duration(15);
        private static readonly Duration ShortestGapBetweenSessions = new Duration(60);
        private static readonly Duration TopUpWindow = Duration.FromDays(30);

        private readonly EconomySettings _settings;
        private readonly PlayerProfile _profile;
        private readonly ReadOnlyArray<LevelChances> _campaign;
        private readonly Seed _seed;
        private readonly int _player;
        private readonly UtcDay _firstDay;
        private readonly List<UtcInstant> _topUps = new List<UtcInstant>();

        private UtcInstant _now;
        private Option<PlayCounters> _counters;
        private Option<UtcInstant> _firstLaunch;
        private int _gold;
        private int _levelsWon;
        private int _attemptsOnLevel;
        private bool _peekedOnLevel;
        private int _freeSparesLeft;
        private LifeCounter _lives;
        private bool _insightTaught;
        private int _charges;
        private int _coveredWinsTowardCharge;
        private int _daysSolved;
        private Option<UtcInstant> _lastInterstitial;
        private int _winsSinceInterstitial;
        private DayCount _interstitials;
        private DayCount _lifeAds;
        private Option<UtcInstant> _lastPurchase;
        private Option<UtcInstant> _lastRewardedAd;
        private bool _starterDecided;
        private bool _wantedUnaffordableSinceTopUp;
        private RemoveAdsPurchase _removeAds = RemoveAdsPurchase.NotOwned;
        private long _netSpend;
        private bool _adsRemovedBySpend;
        private int _skins;

        private int _goldEarnedToday;
        private int _rewardedAdsToday;
        private bool _campaignToday;
        private bool _blockedToday;
        private bool _cutByRewardedAdLimitToday;

        public SimulatedPlayer(EconomySettings settings, PlayerProfile profile, ReadOnlyArray<LevelChances> campaign, Seed seed, int player, UtcDay firstDay)
        {
            _settings = settings;
            _profile = profile;
            _campaign = campaign;
            _seed = seed;
            _player = player;
            _firstDay = firstDay;
            _freeSparesLeft = settings.Onboarding.FreeSpares;
            _lives = LifeCounter.Full(settings.Lives);
        }

        public PlayerTally Tally { get; } = new PlayerTally();

        private bool CampaignFinished => _levelsWon >= _campaign.Count;

        private bool LivesActive => _levelsWon >= _settings.Lives.StartWhenWon.Value;

        /// <summary>The first game ends at the first won level (Q97).</summary>
        private FirstGame FirstGameState => _levelsWon >= 1 ? FirstGame.Completed : FirstGame.InProgress;

        private PlayCounters Counters => _counters.TryGet(out PlayCounters? counters) ? counters : throw new InvalidOperationException("The app has not launched yet.");

        private UtcInstant FirstLaunch => _firstLaunch.TryGet(out UtcInstant firstLaunch) ? firstLaunch : throw new InvalidOperationException("The app has not launched yet.");

        /// <summary>Plays the days, from the first, and returns the counts with the gold and the level held at the end.</summary>
        public PlayerTally Play(int days)
        {
            for (int day = 0; day < days; day++)
            {
                PlayDay(day);
            }

            Tally.Set(Metric.EndGold, _gold);
            Tally.Set(Metric.EndLevel, _levelsWon + 1);
            return Tally;
        }

        private void PlayDay(int day)
        {
            DayPlan plan = DayPlan.Draw(Stream(day, EconomyPurpose.Days), _profile.Play);
            if (day > 0 && !plan.Active)
            {
                return;
            }

            _goldEarnedToday = 0;
            _rewardedAdsToday = 0;
            _campaignToday = false;
            _blockedToday = false;
            _cutByRewardedAdLimitToday = false;
            Pcg32 play = Stream(day, EconomyPurpose.Play);
            Pcg32 daily = Stream(day, EconomyPurpose.Daily);
            Pcg32 shop = Stream(day, EconomyPurpose.Shop);
            long dayStart = checked((_firstDay.Number + day) * SecondsPerDay);
            long window = SecondsPerDay / plan.Sessions;
            for (int session = 0; session < plan.Sessions; session++)
            {
                long planned = dayStart + session * window + plan.Offsets[session] * (window / 2) / PerMille.Whole;
                long start = Math.Max(planned, _now.UnixSeconds + ShortestGapBetweenSessions.Seconds);
                PlaySession(new UtcInstant(start), plan.Attempts[session], session == 0, play, daily, shop);
            }

            EndDay();
        }

        private void EndDay()
        {
            Tally.Add(Metric.ActiveDays);
            Tally.RecordActiveDay(_goldEarnedToday, _campaignToday);
            for (int atLeast = 1; atLeast <= RewardedAdCapState.PerUtcDay; atLeast++)
            {
                if (_rewardedAdsToday >= atLeast)
                {
                    Tally.Add(Metrics.DaysWithRewardedAds(atLeast));
                }
            }

            AddIf(_campaignToday, Metric.CampaignDays);
            AddIf(_blockedToday, Metric.BlockedDays);
            AddIf(_cutByRewardedAdLimitToday, Metric.DaysCutByRewardedAdLimit);
        }

        private void PlaySession(UtcInstant start, int plannedAttempts, bool firstOfDay, Pcg32 play, Pcg32 daily, Pcg32 shop)
        {
            _now = start;
            if (_counters.TryGet(out PlayCounters? counters))
            {
                _counters = Option.Some(counters.Foregrounded(start));
            }
            else
            {
                _counters = Option.Some(PlayCounters.FirstLaunch(start));
                _firstLaunch = Option.Some(start);
            }

            VisitShop(ShopRolls.Draw(shop));
            DailyRolls dailyRolls = DailyRolls.Draw(daily, _profile.Meta.DailyTries);
            if (firstOfDay)
            {
                PlayDaily(dailyRolls);
            }

            PlayCampaign(plannedAttempts, play);
            _counters = Option.Some(Counters.Backgrounded(_now));
        }

        private void PlayCampaign(int plannedAttempts, Pcg32 play)
        {
            for (int played = 0; played < plannedAttempts && !CampaignFinished; played++)
            {
                AttemptRolls rolls = AttemptRolls.Draw(play);
                if (!MayStartAttempt(rolls))
                {
                    // A day the player meant to play the campaign is a campaign day, even when a block stops its first attempt.
                    Tally.Add(Metric.Blocks);
                    Tally.Add(Metric.AttemptsLostToBlocks, plannedAttempts - played);
                    _blockedToday = true;
                    _campaignToday = true;
                    return;
                }

                bool won = PlayAttempt(rolls);
                if (!won && rolls.Quit < _profile.Play.QuitAfterFail.Value)
                {
                    return;
                }
            }
        }

        /// <summary>
        /// Whether the next attempt may start: always on a level already tried (a retry is free, even at no lives), and on a
        /// new level once lives are on only with a life, after the refill, or from a "+1 life" ad the player watches.
        /// </summary>
        private bool MayStartAttempt(AttemptRolls rolls)
        {
            bool newLevel = _attemptsOnLevel == 0;
            if (!newLevel || !LivesActive)
            {
                return true;
            }

            _lives = _lives.At(_now, _settings.Lives);
            return _lives.Held > 0 || WatchedLifeAd(rolls.LifeAd);
        }

        /// <summary>The out-of-lives card's "+1 life" ad (Q104): at most the day's life ads, inside the shared caps, if the player takes it.</summary>
        private bool WatchedLifeAd(int roll)
        {
            if (_lifeAds.On(_now.Day) >= _settings.Lives.LifeAdsPerDay)
            {
                Tally.Add(Metric.LifeAdsWithheldLifeAdLimit);
                return false;
            }

            if (!Counters.AdCap(_now, FirstGameState, new AdCount(0)).AllowsOneMore)
            {
                Tally.Add(Metric.LifeAdsWithheldSharedCaps);
                return false;
            }

            if (roll >= _profile.Meta.LifeAd.Value)
            {
                return false;
            }

            WatchRewardedAd();
            _lifeAds = _lifeAds.Plus(_now.Day);
            _lives = _lives.PlusOne(_settings.Lives);
            Tally.Add(Metric.LifeAds);
            return true;
        }

        /// <summary>One campaign attempt on the next level; true when it ends won, a rescue's win included.</summary>
        private bool PlayAttempt(AttemptRolls rolls)
        {
            LevelChances level = _campaign[_levelsWon];
            bool retry = _attemptsOnLevel > 0;
            _attemptsOnLevel++;
            _campaignToday = true;
            Tally.Add(Metric.Attempts);
            if (level.Number >= _settings.Insight.TaughtAtLevel)
            {
                TeachInsight();
            }

            if (level.Kind == LevelKind.Think && retry && !_peekedOnLevel && _insightTaught && rolls.PeekWanted < _profile.Meta.PeekOnRetry.Value)
            {
                Peek();
            }

            _now = Later(_now, AttemptTime(level.Kind, rolls.Time));
            if (rolls.Outcome < WinChance(level, retry))
            {
                Win(level, StarsOf(level, rolls.Stars));
                return true;
            }

            return PlayFail(level, rolls);
        }

        /// <summary>
        /// The tray filled: the life goes at once (Q102: spent at the fail, before the screen, whatever comes next; the
        /// simulator's reading is one life an attempt, as a rescue continues the attempt), then up to three rounds of the
        /// fail screen and a rescue. True when a rescue wins.
        /// </summary>
        private bool PlayFail(LevelChances level, AttemptRolls rolls)
        {
            SpendLife();
            if (level.Kind == LevelKind.Think)
            {
                TeachInsight();
            }

            var attempt = new AttemptState();
            for (int round = 0; round < FailRoundsPerAttempt; round++)
            {
                FailRolls fail = rolls.Fail(round);
                Rescue rescue = RescueAt(level, fail, attempt);
                if (rescue == Rescue.None)
                {
                    Tally.Add(Metric.FailedAttempts);
                    return false;
                }

                if (fail.Rescue < WinAfter(rescue).Value)
                {
                    Tally.Add(Metric.RescuedWins);
                    Win(level, RescuedStars(level, attempt.Spare));
                    return true;
                }
            }

            Tally.Add(Metric.RescuesCutShort);
            Tally.Add(Metric.FailedAttempts);
            return false;
        }

        /// <summary>The rescue a fail gets: onboarding's free spare before the fail offer opens, then the fail screen's offer and the player's choice.</summary>
        private Rescue RescueAt(LevelChances level, FailRolls fail, AttemptState attempt)
        {
            bool nearMiss = fail.NearMiss < level.NearMiss.Value;
            if (level.Number < _settings.Onboarding.FailOfferFrom)
            {
                bool freeSpare = nearMiss && attempt.Spare == SpareUse.Unused && _freeSparesLeft > 0 && _settings.Onboarding.OffersFreeSpareOn(level.Number);
                if (!freeSpare)
                {
                    return Rescue.None;
                }

                _freeSparesLeft--;
                attempt.Spare = SpareUse.Used;
                Tally.Add(Metric.FreeSpares);
                return Rescue.Spare;
            }

            RewardedAdCapState adCap = Counters.AdCap(_now, FirstGameState, new AdCount(attempt.Ads));
            var context = new OfferContext(
                PlayMode.Campaign,
                attempt.Spare == SpareUse.Used ? new NearMiss.SpareUnavailable() : nearMiss ? new NearMiss.Yes(new MoveCount(1)) : new NearMiss.No(),
                fail.Rewind < level.RewindWinnable.Value ? RewindReach.Winnable : RewindReach.NotWinnable,
                Counters.FailScreensThisSession,
                FailScreen.NotYetShown,
                attempt.Spare,
                adCap);
            switch (FailOffer.Eligible(context))
            {
                case OfferSet.RetryOnly:
                    AddIf(Counters.FailScreensThisSession.Value >= FailOffer.ScreensPerSession, Metric.FailScreensWithheldByCap);
                    return Rescue.None;
                case OfferSet.Screen screen:
                    _counters = Option.Some(Counters.FailScreenShown(_now));
                    _now = Later(_now, FailScreenTime);
                    Tally.Add(Metric.FailScreens);
                    return Chosen(screen.Paid, adCap, fail, attempt);
                default:
                    throw new InvalidOperationException("OfferSet is a closed set.");
            }
        }

        /// <summary>
        /// The player's choice on a fail screen, in the profile's order: the rewarded ad (it grants what the screen says), then
        /// the spare for gold, then the rewind for gold; a gold option the player wants but cannot pay is counted.
        /// </summary>
        private Rescue Chosen(ReadOnlyArray<PaidOption> paid, RewardedAdCapState adCap, FailRolls fail, AttemptState attempt)
        {
            bool sellsSpare = paid.Contains(PaidOption.SpareForGold);
            bool sellsRewind = paid.Contains(PaidOption.RewindForGold);
            bool adForSpare = paid.Contains(PaidOption.AdForSpare);
            bool adForRewind = paid.Contains(PaidOption.AdForRewind);
            AddIf(sellsSpare, Metric.SpareOffers);
            AddIf(sellsRewind, Metric.RewindOffers);
            if (adForSpare || adForRewind)
            {
                Tally.Add(Metric.AdOffers);
            }
            else if (sellsSpare || sellsRewind)
            {
                Tally.Add(WithheldBy(adCap));
            }

            if ((adForSpare || adForRewind) && fail.Ad < _profile.Offers.Ad.Value)
            {
                WatchRewardedAd();
                attempt.Ads++;
                Tally.Add(Metric.FailScreenAds);
                return adForSpare ? attempt.TookSpare() : Rescue.Rewind;
            }

            if (sellsSpare && fail.Spare < _profile.Offers.Spare.Value)
            {
                if (TryPay(_settings.Prices.Spare, Metric.GoldOnSpares))
                {
                    Tally.Add(Metric.SparesBought);
                    return attempt.TookSpare();
                }

                Tally.Add(Metric.SparesWantedUnaffordable);
                _wantedUnaffordableSinceTopUp = true;
            }

            if (sellsRewind && fail.RewindChoice < _profile.Offers.Rewind.Value)
            {
                if (TryPay(_settings.Prices.Rewind, Metric.GoldOnRewinds))
                {
                    Tally.Add(Metric.RewindsBought);
                    return Rescue.Rewind;
                }

                Tally.Add(Metric.RewindsWantedUnaffordable);
                _wantedUnaffordableSinceTopUp = true;
            }

            return Rescue.None;
        }

        /// <summary>The first shared cap that kept the ad off a screen that sold a gold option, in the order the caps are listed (Q4, K24).</summary>
        private static Metric WithheldBy(RewardedAdCapState cap)
        {
            if (cap.FirstGame != FirstGame.Completed)
            {
                return Metric.AdsWithheldFirstGame;
            }

            if (cap.ThisAttempt.Value >= RewardedAdCapState.PerAttempt)
            {
                return Metric.AdsWithheldPerAttempt;
            }

            return cap.ThisSession.Value >= RewardedAdCapState.PerSession ? Metric.AdsWithheldPerSession : Metric.AdsWithheldPerDay;
        }

        /// <summary>The win share of an attempt after this rescue (an estimate of the profile's).</summary>
        private PerMille WinAfter(Rescue rescue) => rescue switch
        {
            Rescue.Spare => _profile.Estimates.WinAfterSpare,
            Rescue.Rewind => _profile.Estimates.WinAfterRewind,
            _ => throw new InvalidOperationException("Only a spare or a rewind rescues an attempt."),
        };

        /// <summary>
        /// A rescued win's stars, by the brief's rule from the peak over every move the attempt played (Q123). The tray was
        /// full at the attempt's first fail: as many bays in use as the level has, PeakPar plus its slack, and the moves a
        /// rewind takes back count, as they were played. A spare adds a bay, which the next park fills. So a rescued win peaks
        /// at the tray's size, or one bay above it when the attempt has taken its spare, whichever rescue won.
        /// </summary>
        private static int RescuedStars(LevelChances level, SpareUse spare)
        {
            int aboveParAtThePeak = spare switch
            {
                SpareUse.Used => level.Slack + 1,
                SpareUse.Unused => level.Slack,
                _ => throw new InvalidOperationException("SpareUse is a closed set."),
            };
            return aboveParAtThePeak switch
            {
                0 => 3,
                1 => 2,
                _ => 1,
            };
        }

        private void Win(LevelChances level, int stars)
        {
            Earn(_settings.Rewards.ForWin(level.Kind).Value, level.Kind == LevelKind.Think ? Metric.GoldFromCoveredWins : Metric.GoldFromPlainWins);
            Earn(checked(_settings.Rewards.PerStar.Value * stars), Metric.GoldFromStars);
            Tally.Add(Metric.LevelsWon);
            if (level.Kind == LevelKind.Think)
            {
                Tally.Add(Metric.CoveredLevelsWon);
                AddIf(_peekedOnLevel, Metric.CoveredLevelsWonAfterPeek);
                EarnChargeForCoveredWin();
            }

            _levelsWon++;
            _attemptsOnLevel = 0;
            _peekedOnLevel = false;
            if (_levelsWon == _settings.Lives.StartWhenWon.Value)
            {
                _lives = LifeCounter.Full(_settings.Lives);
            }

            ShowInterstitialMaybe(level.Number);
        }

        /// <summary>Asks the shipped interstitial rule after a won campaign level (a rescued win counts as any win).</summary>
        private void ShowInterstitialMaybe(LevelNumber won)
        {
            _winsSinceInterstitial++;
            var caps = new InterstitialCapState(
                SinceAccountCreated: Option.None<Duration>(),
                SinceFirstLaunch: Since(FirstLaunch),
                LastInterstitial: _lastInterstitial.TryGet(out UtcInstant last)
                    ? Option.Some(new SinceLastInterstitial(Since(last), new WonLevelCount(_winsSinceInterstitial)))
                    : Option.None<SinceLastInterstitial>(),
                SinceLastPurchase: SinceMaybe(_lastPurchase),
                SinceLastRewardedAd: SinceMaybe(_lastRewardedAd),
                InterstitialsThisUtcDay: new InterstitialCount(_interstitials.On(_now.Day)),
                RewardedAdsThisUtcDay: _settings.RewardedAdDayLimit.AsTheRuleSees(Counters.RewardedAdsOfDay.On(_now.Day)));
            OnboardingStage onboarding = _settings.Onboarding.StageAtTheEndOf(won);
            switch (Interstitials.After(new LevelEndContext(PlayMode.Campaign, new Outcome.Won(), onboarding, Entitlement(), caps)))
            {
                case InterstitialSlot.Show:
                    Tally.Add(Metric.Interstitials);
                    _interstitials = _interstitials.Plus(_now.Day);
                    _lastInterstitial = Option.Some(_now);
                    _winsSinceInterstitial = 0;
                    _now = Later(_now, InterstitialTime);
                    break;
                case InterstitialSlot.Skip skip:
                    Tally.Add(Metrics.SkippedFor(skip.Reason));
                    _cutByRewardedAdLimitToday |= skip.Reason == InterstitialSkipReason.RewardedAdDayLimit;
                    break;
                default:
                    throw new InvalidOperationException("InterstitialSlot is a closed set.");
            }
        }

        private AdEntitlement Entitlement() =>
            RemoveAds.EntitlementOf(new RemoveAdsState(_removeAds, new Money(_settings.Products.Currency, _netSpend), _settings.Products.RemoveAds));

        /// <summary>The Daily Lot (Q99): once it has opened, on the day's first session, played as often as the profile plays it, with the covered levels' skill.</summary>
        private void PlayDaily(DailyRolls rolls)
        {
            bool open = _levelsWon >= _settings.Onboarding.DailyOpensWhenWon.Value;
            if (!open || rolls.Play >= _profile.Meta.Daily.Value)
            {
                return;
            }

            Tally.Add(Metric.DailyPlayed);
            for (int attempt = 0; attempt < rolls.Tries.Count; attempt++)
            {
                _now = Later(_now, AttemptTime(LevelKind.Think, rolls.Times[attempt]));
                PerMille chance = attempt == 0 ? _profile.Skill.Covered.FirstWin : _profile.Skill.Covered.RetryWin;
                if (rolls.Tries[attempt] < chance.Value)
                {
                    SolvedDaily(firstTry: attempt == 0);
                    return;
                }
            }
        }

        private void SolvedDaily(bool firstTry)
        {
            Tally.Add(Metric.DailySolved);
            AddIf(firstTry, Metric.DailySolvedFirstTry);
            Earn(_settings.Rewards.DailyLot.Value, Metric.GoldFromDaily);
            _daysSolved++;
            foreach (StreakReward reward in _settings.Rewards.Streak.Where(reward => reward.DaysSolved == _daysSolved))
            {
                Tally.Add(Metric.StreakRewards);
                Earn(reward.Gold.Value, Metric.GoldFromStreak);
            }

            // A daily solved before Insight is taught gives no charge: the charges begin with the teaching (the simulator's reading).
            if (_insightTaught)
            {
                for (int charge = 0; charge < _settings.Insight.PerDailySolved; charge++)
                {
                    ReceiveCharge();
                }
            }
        }

        /// <summary>
        /// A shop visit at a session's start: a payer's purchases (the starter pack once, when it appears; a gold pack once
        /// the player, since its last one, wanted a gold option it could not pay and holds little gold; Remove Ads), then a
        /// skin for gold. Skins for gold do not count the starter pack's own skin.
        /// </summary>
        private void VisitShop(ShopRolls rolls)
        {
            if (_profile.Spending.Purchasing == Purchasing.Payer)
            {
                Spending spending = _profile.Spending;
                if (!_starterDecided && _levelsWon >= _settings.Onboarding.EndsWhenWon.Value)
                {
                    _starterDecided = true;
                    if (rolls.Starter < spending.Starter.Value)
                    {
                        Buy(_settings.Products.Starter.Price, Metric.StarterPacks);
                        Earn(_settings.Products.Starter.Gold.Value, Metric.GoldFromStarterPack, earnedByPlay: false);
                    }
                }

                _topUps.RemoveAll(topUp => Since(topUp).Seconds >= TopUpWindow.Seconds);
                bool runOut = _wantedUnaffordableSinceTopUp && _gold < spending.TopUpBelow.Value;
                if (runOut && _topUps.Count < spending.PurchasesPer30Days && rolls.TopUp < spending.TopUp.Value)
                {
                    GoldPack pack = _settings.Products.GoldPacks[spending.PackIndex];
                    Buy(pack.Price, Metric.GoldPacks);
                    Earn(pack.Contents.Value, Metric.GoldFromPacks, earnedByPlay: false);
                    _topUps.Add(_now);
                    _wantedUnaffordableSinceTopUp = false;
                }

                bool annoyed = Tally[Metric.Interstitials] >= spending.RemoveAdsAfterInterstitials;
                bool adsShow = Entitlement() == AdEntitlement.Standard;
                if (adsShow && annoyed && rolls.RemoveAds < spending.RemoveAds.Value)
                {
                    _removeAds = RemoveAdsPurchase.Owned;
                    Buy(_settings.Products.RemoveAds, Metric.RemoveAdsBought);
                }
            }

            bool canKeepReserve = _gold >= checked(_settings.Prices.Skin.Value + _profile.Meta.SkinReserve.Value);
            bool buysSkin = _skins < _settings.Products.SkinsForGold && canKeepReserve && rolls.Skin < _profile.Meta.Skin.Value;
            if (buysSkin && TryPay(_settings.Prices.Skin, Metric.GoldOnSkins))
            {
                _skins++;
                Tally.Add(Metric.Skins);
            }
        }

        private void Buy(Money price, Metric product)
        {
            Tally.Add(product);
            Tally.Add(Metric.Spend, price.MinorUnits);
            _netSpend = checked(_netSpend + price.MinorUnits);
            _lastPurchase = Option.Some(_now);
            if (!_adsRemovedBySpend && Entitlement() == AdEntitlement.AdsRemovedBySpend)
            {
                _adsRemovedBySpend = true;
                Tally.Add(Metric.AdsRemovedBySpend);
            }
        }

        private void TeachInsight()
        {
            if (_insightTaught)
            {
                return;
            }

            _insightTaught = true;
            Tally.Add(Metric.InsightTaught);
            for (int charge = 0; charge < _settings.Insight.WhenTaught; charge++)
            {
                ReceiveCharge();
            }
        }

        private void EarnChargeForCoveredWin()
        {
            if (!_insightTaught)
            {
                return;
            }

            _coveredWinsTowardCharge++;
            if (_coveredWinsTowardCharge == _settings.Insight.CoveredWinsPerCharge)
            {
                _coveredWinsTowardCharge = 0;
                ReceiveCharge();
            }
        }

        private void ReceiveCharge()
        {
            Tally.Add(Metric.InsightCharges);
            if (_charges < _settings.Insight.Max)
            {
                _charges++;
            }
            else
            {
                Tally.Add(Metric.InsightChargesLost);
            }
        }

        private void Peek()
        {
            if (_charges == 0)
            {
                Tally.Add(Metric.PeeksWantedWithoutCharge);
                return;
            }

            _charges--;
            _peekedOnLevel = true;
            Tally.Add(Metric.Peeks);
        }

        /// <summary>The level's win chance for this attempt: a retry's or a first attempt's, with a peek leaving part of the fail share.</summary>
        private int WinChance(LevelChances level, bool retry)
        {
            int win = retry ? level.RetryWin.Value : level.FirstWin.Value;
            int fail = PerMille.Whole - win;
            return _peekedOnLevel ? PerMille.Whole - fail * _profile.Estimates.FailLeftByPeek.Value / PerMille.Whole : win;
        }

        private static int StarsOf(LevelChances level, int roll) =>
            roll < level.ThreeStars.Value ? 3 : roll < level.ThreeStars.Value + level.TwoStars.Value ? 2 : 1;

        /// <summary>A life goes at the fail of a level not yet won, once lives are on; with none held, none goes (<see cref="LifeCounter.Spent"/>).</summary>
        private void SpendLife()
        {
            if (!LivesActive)
            {
                return;
            }

            LifeCounter current = _lives.At(_now, _settings.Lives);
            if (current.Held > 0)
            {
                Tally.Add(Metric.LivesSpent);
            }

            _lives = current.Spent(_now, _settings.Lives);
        }

        /// <summary>A rewarded ad watched through: it counts at its end, when its reward comes (<see cref="PlayCounters.RewardedAdWatched"/>).</summary>
        private void WatchRewardedAd()
        {
            _now = Later(_now, RewardedAdTime);
            _counters = Option.Some(Counters.RewardedAdWatched(_now));
            _lastRewardedAd = Option.Some(_now);
            _rewardedAdsToday++;
            Tally.Add(Metric.RewardedAds);
        }

        private bool TryPay(Gold price, Metric spentOn)
        {
            if (_gold < price.Value)
            {
                return false;
            }

            _gold -= price.Value;
            Tally.Add(spentOn, price.Value);
            return true;
        }

        private void Earn(int gold, Metric source, bool earnedByPlay = true)
        {
            _gold = checked(_gold + gold);
            Tally.Add(source, gold);
            if (earnedByPlay)
            {
                _goldEarnedToday = checked(_goldEarnedToday + gold);
            }
        }

        private Duration AttemptTime(LevelKind kind, int roll) =>
            new Duration(checked(_profile.Play.AttemptOf(kind).Seconds * (750 + roll / 2) / PerMille.Whole));

        private Duration Since(UtcInstant earlier) => new Duration(Math.Max(0, _now.UnixSeconds - earlier.UnixSeconds));

        private Option<Duration> SinceMaybe(Option<UtcInstant> earlier) =>
            earlier.TryGet(out UtcInstant moment) ? Option.Some(Since(moment)) : Option.None<Duration>();

        private Pcg32 Stream(int day, EconomyPurpose purpose) => EconomyStreams.For(seed: _seed, profile: _profile.Name, player: _player, day: day, purpose: purpose);

        private void AddIf(bool condition, Metric metric)
        {
            if (condition)
            {
                Tally.Add(metric);
            }
        }

        private static UtcInstant Later(UtcInstant moment, Duration by) => new UtcInstant(checked(moment.UnixSeconds + by.Seconds));

        private static int Roll(Pcg32 stream) => (int)stream.NextBelow(PerMille.Whole);

        /// <summary>What a fail's rescue gave. Closed set.</summary>
        private enum Rescue
        {
            None,
            Spare,
            Rewind,
        }

        /// <summary>The state an attempt carries across its fails: the spare and the rewarded ads it has had.</summary>
        private sealed class AttemptState
        {
            public SpareUse Spare { get; set; } = SpareUse.Unused;

            public int Ads { get; set; }

            public Rescue TookSpare()
            {
                Spare = SpareUse.Used;
                return Rescue.Spare;
            }
        }

        /// <summary>A count kept for one UTC day: it reads zero on any other.</summary>
        private readonly struct DayCount
        {
            private readonly UtcDay _day;
            private readonly int _count;

            private DayCount(UtcDay day, int count)
            {
                _day = day;
                _count = count;
            }

            public int On(UtcDay day) => day == _day ? _count : 0;

            public DayCount Plus(UtcDay day) => new DayCount(day, checked(On(day) + 1));
        }

        /// <summary>The day's plan, drawn whole from the Days stream: whether it is played, its sessions, and each possible session's start and attempts.</summary>
        private sealed class DayPlan
        {
            private DayPlan(bool active, int sessions, int[] offsets, int[] attempts)
            {
                Active = active;
                Sessions = sessions;
                Offsets = offsets;
                Attempts = attempts;
            }

            public bool Active { get; }

            public int Sessions { get; }

            /// <summary>Each session's start within the first half of its share of the day, per mille of that half.</summary>
            public int[] Offsets { get; }

            public int[] Attempts { get; }

            public static DayPlan Draw(Pcg32 stream, PlayHabits play)
            {
                bool active = Roll(stream) < play.ActiveDays.Value;
                int sessions = play.SessionsPerDay.CountAt(Roll(stream));
                int most = play.SessionsPerDay.Weights.Count;
                var offsets = new int[most];
                var attempts = new int[most];
                for (int session = 0; session < most; session++)
                {
                    offsets[session] = Roll(stream);
                    attempts[session] = play.AttemptsPerSession.CountAt(Roll(stream));
                }

                return new DayPlan(active, sessions, offsets, attempts);
            }
        }

        /// <summary>One attempt's numbers, drawn whole from the Play stream whatever the attempt needs, so later attempts keep theirs.</summary>
        private sealed class AttemptRolls
        {
            private readonly FailRolls[] _fails;

            private AttemptRolls(int lifeAd, int peekWanted, int outcome, int stars, int time, int quit, FailRolls[] fails)
            {
                LifeAd = lifeAd;
                PeekWanted = peekWanted;
                Outcome = outcome;
                Stars = stars;
                Time = time;
                Quit = quit;
                _fails = fails;
            }

            public int LifeAd { get; }

            public int PeekWanted { get; }

            public int Outcome { get; }

            public int Stars { get; }

            public int Time { get; }

            public int Quit { get; }

            public FailRolls Fail(int round) => _fails[round];

            public static AttemptRolls Draw(Pcg32 stream)
            {
                int lifeAd = Roll(stream);
                int peekWanted = Roll(stream);
                int outcome = Roll(stream);
                int stars = Roll(stream);
                int time = Roll(stream);
                int quit = Roll(stream);
                var fails = new FailRolls[FailRoundsPerAttempt];
                for (int round = 0; round < fails.Length; round++)
                {
                    fails[round] = FailRolls.Draw(stream);
                }

                return new AttemptRolls(lifeAd, peekWanted, outcome, stars, time, quit, fails);
            }
        }

        /// <summary>One fail's numbers: its near miss and rewind, the player's three choices, and the rescue's outcome.</summary>
        private sealed record FailRolls(int NearMiss, int Rewind, int Ad, int Spare, int RewindChoice, int Rescue)
        {
            public static FailRolls Draw(Pcg32 stream)
            {
                int nearMiss = Roll(stream);
                int rewind = Roll(stream);
                int ad = Roll(stream);
                int spare = Roll(stream);
                int rewindChoice = Roll(stream);
                int rescue = Roll(stream);
                return new FailRolls(nearMiss, rewind, ad, spare, rewindChoice, rescue);
            }
        }

        /// <summary>The Daily Lot's numbers for a session: whether it is played, then each try's outcome and time.</summary>
        private sealed class DailyRolls
        {
            private DailyRolls(int play, ReadOnlyArray<int> tries, ReadOnlyArray<int> times)
            {
                Play = play;
                Tries = tries;
                Times = times;
            }

            public int Play { get; }

            public ReadOnlyArray<int> Tries { get; }

            public ReadOnlyArray<int> Times { get; }

            public static DailyRolls Draw(Pcg32 stream, int tries)
            {
                int play = Roll(stream);
                var outcomes = new int[tries];
                var times = new int[tries];
                for (int attempt = 0; attempt < tries; attempt++)
                {
                    outcomes[attempt] = Roll(stream);
                    times[attempt] = Roll(stream);
                }

                return new DailyRolls(play, ReadOnlyArray.CopyOf(outcomes), ReadOnlyArray.CopyOf(times));
            }
        }

        /// <summary>A shop visit's numbers: the starter pack, a top-up, Remove Ads and a skin.</summary>
        private sealed record ShopRolls(int Starter, int TopUp, int RemoveAds, int Skin)
        {
            public static ShopRolls Draw(Pcg32 stream)
            {
                int starter = Roll(stream);
                int topUp = Roll(stream);
                int removeAds = Roll(stream);
                int skin = Roll(stream);
                return new ShopRolls(starter, topUp, removeAds, skin);
            }
        }
    }
}
