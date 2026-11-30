using System.Globalization;
using System.Linq;
using System.Text;
using PuzzleCore.Jam;
using PuzzleCore.Randomness;

namespace PuzzleCore.Gen
{
    /// <summary>
    /// The greybox build's report (P12, Q88), two CSV files with a header line and lines ending with '\n'. Every figure is
    /// a plain twin's Won per mille over sim's 200 runs ("twin_"), never a covered level's own. Couple k (from 0) is played
    /// at slots 11 + 2k and 12 + 2k of both forms, its first board before its second.
    /// <list type="bullet">
    /// <item>{packId}.couples.csv: one line per couple, in plan order: the build slots of the pair it keeps, each board's
    /// twin figures for Greedy and Planner3, and the gaps that remain between them.</item>
    /// <item>{packId}.candidates.csv: one line per slot of every couple, in slot order: what the build made there (Built,
    /// or the builder's reason for leaving it out), a candidate's twin figures, and whether the couple keeps it as its
    /// first or second board.</item>
    /// </list>
    /// </summary>
    public static class GreyboxReport
    {
        public const string CouplesHeader =
            "couple,first_slot,second_slot,first_twin_greedy,second_twin_greedy,twin_greedy_gap,first_twin_planner3,second_twin_planner3,twin_planner3_gap";

        public const string CandidatesHeader = "couple,slot,result,twin_greedy,twin_planner3,kept";

        public static string CouplesFileName(PackId pack) => pack.Value + ".couples.csv";

        public static string CandidatesFileName(PackId pack) => pack.Value + ".candidates.csv";

        public static string WriteCouples(GreyboxBuild build)
        {
            var csv = new StringBuilder();
            csv.Append(CouplesHeader).Append('\n');
            for (int index = 0; index < build.Couples.Count; index++)
            {
                GreyboxCouple couple = build.Couples[index];
                csv.Append(string.Join(",",
                    Number(index),
                    Number(couple.First.Slot.Value),
                    Number(couple.Second.Slot.Value),
                    Number(couple.First.TwinGreedy.Value),
                    Number(couple.Second.TwinGreedy.Value),
                    Number(couple.GreedyGap.Value),
                    Number(couple.First.TwinPlanner3.Value),
                    Number(couple.Second.TwinPlanner3.Value),
                    Number(couple.Planner3Gap.Value))).Append('\n');
            }

            return csv.ToString();
        }

        public static string WriteCandidates(GreyboxBuild build)
        {
            var csv = new StringBuilder();
            csv.Append(CandidatesHeader).Append('\n');
            for (int index = 0; index < build.Couples.Count; index++)
            {
                GreyboxCouple couple = build.Couples[index];
                var lines = couple.Candidates.Select(candidate => (candidate.Slot, Line: string.Join(",",
                        Number(index),
                        Number(candidate.Slot.Value),
                        "Built",
                        Number(candidate.TwinGreedy.Value),
                        Number(candidate.TwinPlanner3.Value),
                        KeptAs(couple, candidate))))
                    .Concat(couple.Rejected.Select(rejected => (rejected.Slot, Line: string.Join(",",
                        Number(index),
                        Number(rejected.Slot.Value),
                        LotBuildReport.NameOf(rejected.Rejection.Reason),
                        string.Empty,
                        string.Empty,
                        string.Empty))))
                    .OrderBy(line => line.Slot.Value);
                foreach (var line in lines)
                {
                    csv.Append(line.Line).Append('\n');
                }
            }

            return csv.ToString();
        }

        private static string KeptAs(GreyboxCouple couple, GreyboxCandidate candidate) =>
            candidate.Slot == couple.First.Slot ? "first" : candidate.Slot == couple.Second.Slot ? "second" : string.Empty;

        private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);
    }
}
