using System;
using System.Collections.Generic;
using System.Linq;
using PuzzleCore;
using PuzzleCore.Search;

namespace PuzzleEconomy
{
    /// <summary>
    /// A bot's figures on the greybox pack's couples, by level kind: what a profile on the bots' basis copies, and what the
    /// campaign's chances are scaled against (<see cref="CampaignChances"/>). The couples are the levels from
    /// <paramref name="FirstCoupleLevel"/> on (Q88: the warm-up, levels 1-11, lies outside the bands), in both forms, so each
    /// board counts once covered and once plain.
    /// </summary>
    public sealed record GreyboxSkill(string Bot, KindSkill Plain, KindSkill Covered)
    {
        /// <summary>
        /// The bot's figures summed over every form's levels from <paramref name="firstCoupleLevel"/> on: wins of runs, stars of
        /// wins, near misses and winnable rewinds of fails, each per mille rounded down. A bot does not learn, so its retries
        /// win as its first attempts do. Refuses a bot the forms do not all have, or a kind with no runs.
        /// </summary>
        public static GreyboxSkill Of(IReadOnlyList<OddsTable> forms, LevelNumber firstCoupleLevel, string bot)
        {
            if (forms.Count == 0 || !forms.All(form => form.Has(bot)))
            {
                throw new ArgumentException("Every greybox form has the bot's runs.", nameof(bot));
            }

            var plain = new List<BotRuns>();
            var covered = new List<BotRuns>();
            foreach (OddsLevel level in forms.SelectMany(form => form.Levels).Where(level => level.Number >= firstCoupleLevel))
            {
                // Every level of a table has the same bots, and each form has this one.
                BotRuns runs = level.Of(bot).TryGet(out BotRuns? found) ? found : throw new InvalidOperationException("Every level has the bot's runs.");
                switch (level.Kind)
                {
                    case LevelKind.Plan:
                        plain.Add(runs);
                        break;
                    case LevelKind.Think:
                        covered.Add(runs);
                        break;
                    default:
                        throw new InvalidOperationException("LevelKind is a closed set.");
                }
            }

            return new GreyboxSkill(bot, Summed(plain), Summed(covered));
        }

        public KindSkill Of(LevelKind kind) => kind switch
        {
            LevelKind.Plan => Plain,
            LevelKind.Think => Covered,
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown level kind."),
        };

        private static KindSkill Summed(List<BotRuns> levels)
        {
            if (levels.Count == 0)
            {
                throw new ArgumentException("The greybox couples have levels of each kind.", nameof(levels));
            }

            int runs = levels.Sum(level => level.Runs);
            int won = levels.Sum(level => level.Won);
            int fails = levels.Sum(level => level.Fails);
            PerMille firstWin = PerMille.Of(won, runs);
            return new KindSkill(
                firstWin: firstWin,
                retryWin: firstWin,
                threeStars: ShareOf(levels.Sum(level => level.WonThreeStars), won),
                twoStars: ShareOf(levels.Sum(level => level.WonTwoStars), won),
                nearMiss: ShareOf(levels.Sum(level => level.NearMissYes), fails),
                rewindWinnable: ShareOf(levels.Sum(level => level.RewindWinnable), fails));
        }

        /// <summary>part / whole per mille, rounded down; 0 when there is no whole (no wins, or no fails).</summary>
        private static PerMille ShareOf(int part, int whole) => whole == 0 ? new PerMille(0) : PerMille.Of(part, whole);
    }

    /// <summary>
    /// A profile's chances on one campaign level, all per mille: a first attempt's win and a retry's, the stars of a win
    /// (three, two, the rest one), and on a fail the near miss of Yes and the winnable rewind.
    /// </summary>
    public sealed record LevelChances(
        LevelNumber Number,
        LevelKind Kind,
        int Slack,
        PerMille FirstWin,
        PerMille RetryWin,
        PerMille ThreeStars,
        PerMille TwoStars,
        PerMille NearMiss,
        PerMille RewindWinnable);

    /// <summary>
    /// A profile's chances level by level through the campaign: the campaign odds of the profile's bot, scaled by how the
    /// profile's greybox figures stand to that bot's greybox figures (<see cref="GreyboxSkill"/>), kind by kind.
    /// <list type="bullet">
    /// <item>A fail share is scaled: the level's fail share times the profile's greybox fail share over the bot's, so a
    /// profile that fails covered greybox levels half again as often as the bot fails every covered campaign level half
    /// again as often. A retry scales the level's first-attempt fail share by the profile's retry fail share, as a bot's
    /// retry is another first attempt; it never wins less than the profile's retry floor.</item>
    /// <item>The stars, the near miss and the winnable rewind are shares too, scaled the same way.</item>
    /// <item>Every scaled share is rounded down and held to the whole (two stars to what three leave). A profile whose
    /// figures equal the bot's plays exactly the bot's odds. A share the bot's greybox figure is zero for cannot be scaled:
    /// it stays as it is when the profile's figure is zero too, and the chances are refused otherwise.</item>
    /// </list>
    /// </summary>
    public static class CampaignChances
    {
        public static ReadOnlyArray<LevelChances> For(PlayerProfile profile, OddsTable campaign, GreyboxSkill botGreybox)
        {
            if (!string.Equals(profile.Skill.Bot, botGreybox.Bot, StringComparison.Ordinal) || !campaign.Has(profile.Skill.Bot))
            {
                throw new ArgumentException("The profile's bot has runs in the campaign odds and is the bot of the greybox figures.", nameof(botGreybox));
            }

            var chances = new LevelChances[campaign.Levels.Count];
            for (int index = 0; index < chances.Length; index++)
            {
                chances[index] = ChancesOn(campaign.Levels[index], profile, botGreybox);
            }

            return ReadOnlyArray.CopyOf(chances);
        }

        private static LevelChances ChancesOn(OddsLevel level, PlayerProfile profile, GreyboxSkill botGreybox)
        {
            BotRuns runs = level.Of(profile.Skill.Bot).TryGet(out BotRuns? found) ? found : throw new InvalidOperationException("Every campaign level has the bot's runs.");
            KindSkill player = profile.Skill.Of(level.Kind);
            KindSkill bot = botGreybox.Of(level.Kind);

            int fail = PerMille.Whole - PerMille.Of(runs.Won, runs.Runs).Value;
            int firstFail = Scaled(share: fail, target: FailOf(player.FirstWin), reference: FailOf(bot.FirstWin));
            int retryFail = Math.Min(Scaled(share: fail, target: FailOf(player.RetryWin), reference: FailOf(bot.FirstWin)), PerMille.Whole - profile.Estimates.RetryWinFloor.Value);
            int three = Scaled(share: ShareOf(runs.WonThreeStars, runs.Won), target: player.ThreeStars.Value, reference: bot.ThreeStars.Value);
            int two = Math.Min(PerMille.Whole - three, Scaled(share: ShareOf(runs.WonTwoStars, runs.Won), target: player.TwoStars.Value, reference: bot.TwoStars.Value));
            return new LevelChances(
                level.Number,
                level.Kind,
                level.Slack,
                FirstWin: new PerMille(PerMille.Whole - firstFail),
                RetryWin: new PerMille(PerMille.Whole - retryFail),
                ThreeStars: new PerMille(three),
                TwoStars: new PerMille(two),
                NearMiss: new PerMille(Scaled(share: ShareOf(runs.NearMissYes, runs.Fails), target: player.NearMiss.Value, reference: bot.NearMiss.Value)),
                RewindWinnable: new PerMille(Scaled(share: ShareOf(runs.RewindWinnable, runs.Fails), target: player.RewindWinnable.Value, reference: bot.RewindWinnable.Value)));
        }

        /// <summary>
        /// A per-mille share times target / reference, rounded down and held to the whole. With a reference of zero the share
        /// stays as it is when the target is zero too; any other target cannot be scaled from it.
        /// </summary>
        internal static int Scaled(int share, int target, int reference)
        {
            if (reference == 0)
            {
                return target == 0
                    ? share
                    : throw new ArgumentException("A profile's figure cannot be scaled from a bot figure of zero.", nameof(reference));
            }

            long scaled = checked((long)share * target / reference);
            return (int)Math.Min(PerMille.Whole, scaled);
        }

        private static int FailOf(PerMille win) => PerMille.Whole - win.Value;

        /// <summary>part / whole per mille, rounded down; 0 when there is no whole.</summary>
        private static int ShareOf(int part, int whole) => whole == 0 ? 0 : PerMille.Of(part, whole).Value;
    }
}
