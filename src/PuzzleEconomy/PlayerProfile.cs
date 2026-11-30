using System;
using System.Linq;
using PuzzleClient;
using PuzzleCore;
using PuzzleCore.Search;
using PuzzleMeta;

namespace PuzzleEconomy
{
    /// <summary>
    /// Where a profile's skill figures come from. Closed set. Bots: copied from a bot's runs on the greybox pack's couples,
    /// so they are provisional and a test holds them equal to that bot's (<see cref="GreyboxSkill"/>); Testers: measured
    /// by P13 on the same levels, which replaces the bots' figures.
    /// </summary>
    public enum SkillBasis
    {
        Bots,
        Testers,
    }

    /// <summary>
    /// How a profile plays one level kind, in the terms P13 measures on the greybox pack's couples: the win share of first
    /// attempts and of retries (an attempt after a fail on the same level), the shares of wins at three and at two stars,
    /// and of fails the shares with a near miss of Yes (the spare is sold) and with a winnable rewind (the rewind is sold).
    /// Build it with named arguments: every figure is per mille.
    /// </summary>
    public sealed record KindSkill
    {
        public KindSkill(PerMille firstWin, PerMille retryWin, PerMille threeStars, PerMille twoStars, PerMille nearMiss, PerMille rewindWinnable)
        {
            if (threeStars.Value + twoStars.Value > PerMille.Whole)
            {
                throw new ArgumentException("The shares of wins at three and at two stars add up to at most the whole.", nameof(twoStars));
            }

            FirstWin = firstWin;
            RetryWin = retryWin;
            ThreeStars = threeStars;
            TwoStars = twoStars;
            NearMiss = nearMiss;
            RewindWinnable = rewindWinnable;
        }

        public PerMille FirstWin { get; }

        public PerMille RetryWin { get; }

        public PerMille ThreeStars { get; }

        public PerMille TwoStars { get; }

        public PerMille NearMiss { get; }

        public PerMille RewindWinnable { get; }
    }

    /// <summary>
    /// A profile's skill: the bot whose campaign odds shape its level-by-level chances, and its own figures by level kind on
    /// the greybox pack. The campaign's chances are the bot's, scaled by how the profile's greybox figures stand to the
    /// bot's (<see cref="CampaignChances"/>), so a profile on the bots' basis plays exactly the bot's odds.
    /// </summary>
    public sealed record Skill(SkillBasis Basis, string Bot, KindSkill Plain, KindSkill Covered)
    {
        public KindSkill Of(LevelKind kind) => kind switch
        {
            LevelKind.Plan => Plain,
            LevelKind.Think => Covered,
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown level kind."),
        };
    }

    /// <summary>
    /// Estimates no bot run gives, all per mille: the win share of an attempt after a spare and after a rewind (P13's records
    /// measure both), the least win share of a retry (players learn a level, bots do not; it keeps a level the bot never
    /// wins winnable), and how much a peek leaves of a covered attempt's fail share (testers get no Insight, so this stays
    /// an estimate). Build it with named arguments.
    /// </summary>
    public sealed record Estimates(PerMille WinAfterSpare, PerMille WinAfterRewind, PerMille RetryWinFloor, PerMille FailLeftByPeek);

    /// <summary>
    /// A distribution over the counts 1, 2, ... n as per-mille weights, the first for 1, which add up to the whole: how many
    /// game sessions a day, or attempts a session.
    /// </summary>
    public sealed record CountWeights
    {
        public CountWeights(ReadOnlyArray<int> weights)
        {
            if (weights.Count == 0 || weights.Any(weight => weight < 0) || weights.Sum() != PerMille.Whole)
            {
                throw new ArgumentException("Per-mille weights for 1, 2, ... are never negative and add up to 1000.", nameof(weights));
            }

            Weights = weights;
        }

        /// <summary>The weight of each count, the first for 1.</summary>
        public ReadOnlyArray<int> Weights { get; }

        /// <summary>The count a roll in 0-999 lands on: the first whose weights up to it pass the roll.</summary>
        public int CountAt(int roll)
        {
            if (roll < 0 || roll >= PerMille.Whole)
            {
                throw new ArgumentOutOfRangeException(nameof(roll), roll, "A roll lies in 0-999.");
            }

            int upTo = 0;
            for (int index = 0; index < Weights.Count; index++)
            {
                upTo += Weights[index];
                if (roll < upTo)
                {
                    return index + 1;
                }
            }

            throw new InvalidOperationException("The weights add up to 1000, so every roll lands on a count.");
        }

        /// <summary>The mean count, in thousandths.</summary>
        public int MeanThousandths => Weights.Select((weight, index) => weight * (index + 1)).Sum();
    }

    /// <summary>
    /// How a profile plays its days (P13 measures the game sessions and the levels per session): the share of days it plays,
    /// game sessions a day and campaign attempts a session, the share of fails after which it leaves the session, and how
    /// long an attempt takes by level kind. Build it with named arguments.
    /// </summary>
    public sealed record PlayHabits(
        PerMille ActiveDays,
        CountWeights SessionsPerDay,
        CountWeights AttemptsPerSession,
        PerMille QuitAfterFail,
        Duration PlainAttempt,
        Duration CoveredAttempt)
    {
        public Duration AttemptOf(LevelKind kind) => kind switch
        {
            LevelKind.Plan => PlainAttempt,
            LevelKind.Think => CoveredAttempt,
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown level kind."),
        };
    }

    /// <summary>
    /// What a profile takes on the fail screen, per mille of the screens that offer it: the rewarded ad, and, of the screens
    /// that sell it and where the player can pay, the spare and the rewind. It looks at them in that order. Build it with
    /// named arguments.
    /// </summary>
    public sealed record OfferTakeUp(PerMille Ad, PerMille Spare, PerMille Rewind);

    /// <summary>
    /// The meta habits, all estimates until release data (the greybox has no daily, lives or Insight): the share of active
    /// days with the Daily Lot played, and how many tries it gets; the share of out-of-lives cards where the "+1 life" ad is
    /// watched; the share of covered retries where a peek is wanted; the share of shop visits where a skin is bought when
    /// the player can keep <see cref="SkinReserve"/> gold after it. Build it with named arguments.
    /// </summary>
    public sealed record MetaHabits(PerMille Daily, int DailyTries, PerMille LifeAd, PerMille PeekOnRetry, PerMille Skin, Gold SkinReserve);

    /// <summary>Whether a profile buys with real money. Closed set. None also stands for players under 18, whose purchases are off by default (Q110).</summary>
    public enum Purchasing
    {
        None,
        Payer,
    }

    /// <summary>
    /// How a payer spends, all estimates until release (test gold is not money): the share of payers who buy the starter
    /// pack when it appears; at a session's start below <see cref="TopUpBelow"/> gold, the share of times it buys the gold
    /// pack at <see cref="PackIndex"/>, at most <see cref="PurchasesPer30Days"/> purchases in 30 days; and the share of
    /// shop visits where it buys Remove Ads, while ads still show, once it has seen <see cref="RemoveAdsAfterInterstitials"/>
    /// interstitials. Build it with named arguments.
    /// </summary>
    public sealed record Spending(
        Purchasing Purchasing,
        PerMille Starter,
        PerMille TopUp,
        Gold TopUpBelow,
        int PackIndex,
        int PurchasesPer30Days,
        PerMille RemoveAds,
        int RemoveAdsAfterInterstitials)
    {
        /// <summary>Nothing is ever bought.</summary>
        public static Spending NeverBuys { get; } =
            new(Purchasing: Purchasing.None, Starter: new PerMille(0), TopUp: new PerMille(0), TopUpBelow: new Gold(0), PackIndex: 0, PurchasesPer30Days: 0, RemoveAds: new PerMille(0), RemoveAdsAfterInterstitials: 0);
    }

    /// <summary>
    /// A simulated kind of player: its name, its share of the population (the profiles' shares add up to the whole), and its
    /// skill, estimates and habits. Every behavioural figure is provisional until P13's tester data or release data
    /// replaces it; the economy simulation report says which.
    /// </summary>
    public sealed record PlayerProfile(
        string Name,
        PerMille Share,
        Skill Skill,
        Estimates Estimates,
        PlayHabits Play,
        OfferTakeUp Offers,
        MetaHabits Meta,
        Spending Spending);
}
