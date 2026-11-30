using System;
using System.Globalization;
using System.Linq;
using System.Text;
using PuzzleCore;

namespace PuzzleEconomy
{
    /// <summary>
    /// The econ command's report, as text and as CSV: written with invariant numbers and '\n' line ends, like the engine's
    /// other reports. Not a contract.
    /// </summary>
    public static class EconomyReport
    {
        public const string BaseHeader = "profile,metric,total,per_active_day_thousandths,per_player_thousandths";

        /// <summary>The headline figures of each profile per campaign day, the only days they happen on.</summary>
        private static readonly (Metric Metric, string Name)[] Headline =
        {
            (Metric.Attempts, "attempts"),
            (Metric.LevelsWon, "levels won"),
            (Metric.FailScreens, "fail screens"),
            (Metric.SparesBought, "spares bought"),
            (Metric.RewindsBought, "rewinds bought"),
            (Metric.RewardedAds, "rewarded ads"),
            (Metric.LifeAds, "life ads"),
            (Metric.Interstitials, "interstitials"),
            (Metric.Peeks, "peeks"),
            (Metric.Blocks, "blocks"),
        };

        private static string BasisName(SkillBasis basis) => basis switch
        {
            SkillBasis.Bots => "bots (provisional until P13)",
            SkillBasis.Testers => "testers (P13)",
            _ => throw new ArgumentOutOfRangeException(nameof(basis), basis, "Unknown skill basis."),
        };

        public static string Text(EconomyInputs inputs, Derivation derivation)
        {
            var text = new StringBuilder();
            EconomyResult result = derivation.Base;
            Line(text, "profiles (share, bot, basis):");
            foreach (PlayerProfile profile in inputs.Profiles)
            {
                Line(text, string.Concat(
                    "  ", profile.Name, ": ", Number(profile.Share.Value), "‰, ", profile.Skill.Bot, ", ", BasisName(profile.Skill.Basis)));
            }

            Line(text, string.Concat(
                "base run: ", Number(result.Run.PlayersPerProfile), " players a profile, ", Number(result.Run.Days), " days, seed ", result.Run.Seed.ToString()));
            foreach (ProfileResult profile in result.Profiles)
            {
                Line(text, string.Concat(
                    "  ", profile.Profile.Name, " per campaign day: ",
                    string.Join(", ", Headline.Select(figure => figure.Name + " " + Thousandths(profile.PerCampaignDayThousandths(figure.Metric)))),
                    "; dailies solved per active day ", Thousandths(profile.PerActiveDayThousandths(Metric.DailySolved)),
                    "; campaign days ", Number(profile.Total(Metric.CampaignDays) / profile.Players),
                    " and active days ", Number(profile.Total(Metric.ActiveDays) / profile.Players),
                    " a player; level reached ", Number(profile.Total(Metric.EndLevel) / profile.Players),
                    "; gold held at the end ", Number(profile.Total(Metric.EndGold) / profile.Players),
                    "; spend ", Number(profile.Total(Metric.Spend) / profile.Players), " minor units a player"));
            }

            foreach (Sweep sweep in derivation.Sweeps)
            {
                Line(text, "sweep, " + sweep.Name + ": " + sweep.Test);
                foreach (SweepRow row in sweep.Rows)
                {
                    Line(text, string.Concat("  ", row.Passes ? "pass  " : "fail  ", row.Variant, ": ", row.Figures));
                }

                Line(text, "  chosen: " + sweep.Chosen);
            }

            Line(text, "derived numbers" + (inputs.SkillIsProvisional ? " (provisional: the skill is the bots' until P13's tester data replaces it):" : ":"));
            foreach (DerivedNumber number in derivation.Numbers)
            {
                Line(text, "  " + number.Name + ": " + number.Value);
                Line(text, "    " + number.Derivation);
            }

            return text.ToString();
        }

        /// <summary>Every metric of every profile of a run: its total, and per active day and per player in thousandths.</summary>
        public static string BaseCsv(EconomyResult result)
        {
            var csv = new StringBuilder();
            csv.Append(BaseHeader).Append('\n');
            foreach (ProfileResult profile in result.Profiles)
            {
                foreach (Metric metric in Metrics.All)
                {
                    csv.Append(string.Join(",", profile.Profile.Name, Metrics.NameOf(metric), Number(profile.Total(metric)),
                        Number(profile.PerActiveDayThousandths(metric)), Number(profile.PerPlayerThousandths(metric)))).Append('\n');
                }
            }

            return csv.ToString();
        }

        private static void Line(StringBuilder text, string line) => text.Append(line).Append('\n');

        private static string Thousandths(long thousandths) => string.Concat(
            (thousandths / PerMille.Whole).ToString(CultureInfo.InvariantCulture), ".",
            (thousandths % PerMille.Whole / 10).ToString("00", CultureInfo.InvariantCulture));

        private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);
    }
}
