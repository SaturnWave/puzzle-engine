using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using PuzzleCore.Gen;
using PuzzleCore.Jam;
using PuzzleCore.Randomness;

namespace PuzzleCore.Cli
{
    /// <summary>
    /// "greybox &lt;packId&gt; [outDir] [--plan &lt;plan.json&gt;]": the greybox build (P12, Q88, <see cref="LotGreybox"/>) of
    /// the greybox plan that --plan names (packs/jam/greybox/greybox-jam.plan.json; the golden plan the CLI falls back to
    /// is no greybox plan), with one line per slot as it is built and, in a couple, measured on its plain twin, then one
    /// line per couple with the pair it keeps. With outDir it grades both forms and writes their pack files and the build's
    /// report (<see cref="LotGreyboxFiles"/>). Exit code 1 if the plan does not fit the build (a warm-up slot left out, or a
    /// couple whose slots built other than three candidates, each named on its own line with what to change), a bot run
    /// broke the engine's rules (an engine fault) or the files cannot be written; 2 on bad arguments or a plan that is no
    /// greybox plan. The plan's slot counts fit one pack id: under a new one, change the first couple named and build again
    /// until none is.
    /// </summary>
    internal static class GreyboxCommand
    {
        public static int Run(string packText, string? outDirectory, LotContentPlan content, TextWriter output)
        {
            if (!PackId.Parse(packText).TryGet(out PackId pack) || outDirectory is { Length: 0 })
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

            string[] places = PlacesOf(plan);
            Stopwatch clock = Stopwatch.StartNew();
            GreyboxResult result;
            try
            {
                result = LotGreybox.Build(pack, plan, WorkerCount.EveryProcessor, (slot, candidate) => output.Write(SlotLine(places, slot, candidate)));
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
                case GreyboxResult.Misfit misfit:
                    foreach (RejectedSlot rejected in misfit.WarmUpRejected)
                    {
                        output.Write(string.Concat("warm-up slot ", Number(rejected.Slot.Value), " left out: ", rejected.Rejection.Reason.ToString(), "\n"));
                    }

                    foreach (CoupleMisfit couple in misfit.MisfitCouples)
                    {
                        output.Write(MisfitLine(couple));
                    }

                    return 1;
                case GreyboxResult.Built built:
                    for (int index = 0; index < built.Build.Couples.Count; index++)
                    {
                        output.Write(CoupleLine(index, built.Build.Couples[index]));
                    }

                    return Finish(built.Build, outDirectory, clock, output);
                default:
                    throw new InvalidOperationException("GreyboxResult is a closed set.");
            }
        }

        /// <summary>With an output folder, both forms graded and written with the report; the closing line either way.</summary>
        private static int Finish(GreyboxBuild build, string? outDirectory, Stopwatch clock, TextWriter output)
        {
            string forms = string.Concat(
                "forms ", build.FormPack(GreyboxForm.A).Value, " and ", build.FormPack(GreyboxForm.B).Value, ": ",
                Number(build.FormLength), " levels each, ");
            if (outDirectory is null)
            {
                output.Write(forms + "not written (no output folder), " + Milliseconds(clock) + " ms\n");
                return 0;
            }

            try
            {
                LotGreyboxFiles.Write(build, outDirectory);
            }
            catch (IOException problem)
            {
                return CannotWrite(outDirectory, problem, output);
            }
            catch (UnauthorizedAccessException problem)
            {
                return CannotWrite(outDirectory, problem, output);
            }

            output.Write(forms + "graded and written to " + outDirectory + ", " + Milliseconds(clock) + " ms\n");
            return 0;
        }

        /// <summary>One line for the user, without a stack trace; always exit code 1.</summary>
        private static int CannotWrite(string outDirectory, Exception problem, TextWriter output)
        {
            output.Write("cannot write the forms to " + outDirectory + ": " + problem.Message + "\n");
            return 1;
        }

        /// <summary>Each slot's place in the plan, by slot: "warm-up" or "couple {k}".</summary>
        private static string[] PlacesOf(GreyboxPlan plan)
        {
            var places = new string[plan.Length];
            foreach (LevelIndex slot in GreyboxPlan.WarmUp.Slots)
            {
                places[slot.Value] = "warm-up";
            }

            for (int couple = 0; couple < plan.Couples.Count; couple++)
            {
                foreach (LevelIndex slot in plan.Couples[couple].Slots)
                {
                    places[slot.Value] = "couple " + Number(couple);
                }
            }

            return places;
        }

        private static string SlotLine(string[] places, PackSlot slot, Option<GreyboxCandidate> candidate)
        {
            string start = string.Concat(Number(slot.Slot.Value).PadLeft(4), "  ", places[slot.Slot.Value], "  ");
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
            return candidate.TryGet(out GreyboxCandidate? measured)
                ? string.Concat(
                    start, level, "  plain twin: greedyWon=", Number(measured.TwinGreedy.Value),
                    " planner3Won=", Number(measured.TwinPlanner3.Value), " (per mille)\n")
                : start + level + (built.Level.Level.IsCoveredLevel ? "  COVERED" : string.Empty) + "\n";
        }

        private static string LevelText(BuiltLevel built) => string.Concat(
            built.Level.Size.ToString(), "  n=", Number(built.Level.VehicleCount), "  bays=", built.Level.Bays.ToString(),
            "  peakPar=", built.PeakPar.ToString(), "  slack=", Number(built.Slack));

        private static string CoupleLine(int index, GreyboxCouple couple) => string.Concat(
            "couple ", Number(index), ": keeps slots ", Number(couple.First.Slot.Value), " and ", Number(couple.Second.Slot.Value),
            " of ", Number(couple.Candidates.Count), "; plain twins' Won per mille: Greedy ", Number(couple.First.TwinGreedy.Value),
            " and ", Number(couple.Second.TwinGreedy.Value), " (gap ", Number(couple.GreedyGap.Value), "), Planner3 ",
            Number(couple.First.TwinPlanner3.Value), " and ", Number(couple.Second.TwinPlanner3.Value), " (gap ", Number(couple.Planner3Gap.Value), ")\n");

        private static string MisfitLine(CoupleMisfit couple) => string.Concat(
            "couple ", Number(couple.Couple), " (slots ", Number(couple.Slots.Start.Value), "-", Number(couple.Slots.Last.Value),
            "): candidates built ", Number(couple.CandidatesBuilt), ", a couple needs ", Number(GreyboxPlan.CandidatesPerCouple),
            ": give its segment ", couple.CandidatesBuilt < GreyboxPlan.CandidatesPerCouple ? "more" : "fewer", " slots\n");

        private static string Milliseconds(Stopwatch clock) => clock.ElapsedMilliseconds.ToString(CultureInfo.InvariantCulture);

        private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);
    }
}
