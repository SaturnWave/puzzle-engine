using System;
using System.Globalization;
using System.Linq;
using System.Text;
using PuzzleCore.Jam;
using PuzzleCore.Records;

namespace PuzzleCore.Gen
{
    /// <summary>
    /// A pack's build report, {packId}.build.csv (Q29): a header line, then one line per slot the pack leaves out, in slot
    /// order: the id it would have had, its slot, the builder's reason and, for a plain or a gates reject, the failure of
    /// each try in try order (the bot gates' refusals among them, P10), joined by ';'. Lines end with '\n'. A pack with no
    /// rejected slot has only the header.
    /// </summary>
    public static class LotBuildReport
    {
        public const string Header = "level_id,slot,reason,generator_tries";

        public static string Write(GradedLotPack pack)
        {
            var csv = new StringBuilder();
            csv.Append(Header).Append('\n');
            foreach (RejectedSlot rejected in pack.Rejected)
            {
                csv.Append(string.Join(",",
                    LevelId.For(pack.Pack, rejected.Slot).Or(default).Value,
                    rejected.Slot.Value.ToString(CultureInfo.InvariantCulture),
                    NameOf(rejected.Rejection.Reason),
                    string.Join(";", rejected.Rejection.GeneratorTries.Select(NameOf)))).Append('\n');
            }

            return csv.ToString();
        }

        internal static string NameOf(BuildFailure reason) => reason switch
        {
            BuildFailure.PlainRejected => "PlainRejected",
            BuildFailure.CoverRejected => "CoverRejected",
            BuildFailure.GatesRejected => "GatesRejected",
            _ => throw new ArgumentOutOfRangeException(nameof(reason), reason, "Unknown build failure."),
        };

        private static string NameOf(TryFailure failure) => failure switch
        {
            TryFailure.NoExitOrder => "NoExitOrder",
            TryFailure.NoPlacement => "NoPlacement",
            TryFailure.LoaderRejected => "LoaderRejected",
            TryFailure.TooFewBlocked => "TooFewBlocked",
            TryFailure.SolverBudget => "SolverBudget",
            TryFailure.SlackOutOfBand => "SlackOutOfBand",
            TryFailure.WitnessUnsolvable => "WitnessUnsolvable",
            TryFailure.NotNovel => "NotNovel",
            TryFailure.GreedyAboveCap => "GreedyAboveCap",
            TryFailure.Planner1BelowFloor => "Planner1BelowFloor",
            TryFailure.Planner3BelowBand => "Planner3BelowBand",
            TryFailure.Planner3AboveBand => "Planner3AboveBand",
            _ => throw new ArgumentOutOfRangeException(nameof(failure), failure, "Unknown try failure."),
        };
    }
}
