using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using PuzzleCore.Gen;
using PuzzleCore.Jam;
using PuzzleCore.Randomness;

namespace PuzzleCore.Cli
{
    /// <summary>
    /// "greybox &lt;packId&gt; [outDir] [--plan &lt;plan.json&gt;]": the greybox build (P12, Q88, <see cref="LotGreybox"/>) of
    /// the greybox plan that --plan names (packs/jam/greybox/greybox-jam.plan.json; the golden plan the CLI falls back to
    /// is no greybox plan), with one line per slot as it is built and, in a couple, measured on its plain twin, then one
    /// line per couple with the pair it keeps. With outDir it writes both forms' pack files and the build's report
    /// (<see cref="LotGreyboxFiles"/>). Exit code 1 if the build left out a warm-up slot or built fewer than two candidates
    /// for a couple (each named on its own line), or a bot run broke the engine's rules (an engine fault); 2 on bad
    /// arguments or a plan that is no greybox plan.
    /// </summary>
    internal static class GreyboxCommand
    {
        public static int Run(string packText, string? outDirectory, LotContentPlan content, TextWriter output)
        {
            if (!PackId.Parse(packText).TryGet(out PackId pack))
            {
                output.Write("usage: greybox <packId> [outDir] [--plan <plan.json>]\n");
                return 2;
            }

            GreyboxPlan plan;
            switch (GreyboxPlan.Of(content))
            {
                case GreyboxPlanResult.Read read:
                    plan = read.Plan;
                    break;
                case GreyboxPlanResult.NotGreybox notGreybox:
                    output.Write(string.Concat(
                        "the plan is no greybox plan: ", notGreybox.Problem.ToString(), " in segment ", Number(notGreybox.Segment), "\n"));
                    return 2;
                default:
                    throw new InvalidOperationException("GreyboxPlanResult is a closed set.");
            }

            if (!LotGreybox.HasRoomForIds(pack, plan))
            {
                output.Write("the pack id is too long: the forms' level ids {packId}-a-{slot:0000} have at most 64 characters\n");
                return 2;
            }

            Stopwatch clock = Stopwatch.StartNew();
            GreyboxResult result;
            try
            {
                result = LotGreybox.Build(pack, plan, WorkerCount.EveryProcessor, (slot, candidate) => output.Write(SlotLine(plan, slot, candidate)));
            }
            catch (InvalidOperationException fault)
            {
                // The bots play while the build runs (the bot gates and the candidates' figures); a run that breaks the
                // engine's rules says where.
                output.Write("engine fault: " + fault.Message + "\n");
                return 1;
            }

            switch (result)
            {
                case GreyboxResult.Incomplete incomplete:
                    foreach (RejectedSlot rejected in incomplete.WarmUpRejected)
                    {
                        output.Write(string.Concat("warm-up slot ", Number(rejected.Slot.Value), " left out: ", rejected.Rejection.Reason.ToString(), "\n"));
                    }

                    foreach (ShortCouple couple in incomplete.Couples)
                    {
                        output.Write(string.Concat(
                            "couple ", Number(couple.Couple), " (slots ", Number(couple.Slots.Start.Value), "-", Number(couple.Slots.Last.Value),
                            "): candidates built ", Number(couple.Candidates), ", a couple needs 2: give its segment more slots\n"));
                    }

                    return 1;
                case GreyboxResult.Built built:
                    GreyboxBuild build = built.Build;
                    for (int index = 0; index < build.Couples.Count; index++)
                    {
                        output.Write(CoupleLine(index, build.Couples[index]));
                    }

                    if (outDirectory is not null)
                    {
                        LotGreyboxFiles.Write(build, outDirectory);
                    }

                    output.Write(string.Concat(
                        "forms ", build.FormPack(GreyboxForm.A).Value, " and ", build.FormPack(GreyboxForm.B).Value, ": ",
                        Number(build.FormLength), " levels each, ", clock.ElapsedMilliseconds.ToString(CultureInfo.InvariantCulture), " ms\n"));
                    return 0;
                default:
                    throw new InvalidOperationException("GreyboxResult is a closed set.");
            }
        }

        private static string SlotLine(GreyboxPlan plan, PackSlot slot, Option<GreyboxCandidate> candidate)
        {
            string start = Number(slot.Slot.Value).PadLeft(4) + "  ";
            BuildResult.Built built;
            switch (slot.Result)
            {
                case BuildResult.Built builtSlot:
                    built = builtSlot;
                    break;
                case BuildResult.Rejected rejected:
                    return start + "REJECTED  " + rejected.Reason.ToString() + "\n";
                default:
                    throw new InvalidOperationException("BuildResult is a closed set.");
            }

            string level = LevelText(built.Level);
            if (!candidate.TryGet(out GreyboxCandidate? measured))
            {
                return start + "warm-up  " + level + (built.Level.Level.IsCoveredLevel ? "  COVERED" : string.Empty) + "\n";
            }

            int couple = Enumerable.Range(0, plan.Couples.Count).Single(index => plan.Couples[index].Holds(slot.Slot));
            return string.Concat(
                start, "couple ", Number(couple), "  ", level,
                "  plain twin: greedyWon=", Number(measured.Greedy.Value), " planner3Won=", Number(measured.Planner3.Value), " (per mille)\n");
        }

        private static string LevelText(BuiltLevel built) => string.Concat(
            built.Level.Size.ToString(), "  n=", Number(built.Level.VehicleCount), "  bays=", built.Level.Bays.ToString(),
            "  peakPar=", built.PeakPar.ToString(), "  slack=", Number(built.Slack));

        private static string CoupleLine(int index, GreyboxCouple couple) => string.Concat(
            "couple ", Number(index), ": keeps slots ", Number(couple.First.Slot.Value), " and ", Number(couple.Second.Slot.Value),
            " of ", Number(couple.Candidates.Count), "; plain twins' Won per mille: Greedy ", Number(couple.First.Greedy.Value),
            " and ", Number(couple.Second.Greedy.Value), " (gap ", Number(couple.GreedyGap.Value), "), Planner3 ",
            Number(couple.First.Planner3.Value), " and ", Number(couple.Second.Planner3.Value), " (gap ", Number(couple.Planner3Gap.Value), ")\n");

        private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);
    }
}
