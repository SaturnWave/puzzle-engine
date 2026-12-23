using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using PuzzleCore.Bot;
using PuzzleCore.Gen;
using PuzzleCore.Jam;
using PuzzleCore.Randomness;
using PuzzleCore.Records;
using PuzzleCore.Search;

namespace PuzzleCore.Cli
{
    /// <summary>
    /// "sim &lt;packId&gt; &lt;count&gt; [outDir] [--plan &lt;plan.json&gt;]" (Q84): plays slots 0..count-1 of a pack, built
    /// from the content plan (the golden plan without the option, <see cref="PlanOption"/>), with Covered Lot's four bots,
    /// 200 runs each (<see cref="LotSim"/>), and prints one line per slot: each profile's Won per mille, then Planner3's
    /// near-miss Yes per mille of its fails and its late fails per mille of its fails. With outDir it writes the two
    /// reports and Planner3's sample records (<see cref="LotSimFiles"/>), creating the folder before the run so a bad path
    /// fails at once. Exit code 1 on an engine fault, 2 on bad arguments, a count past the plan's end, an output folder it
    /// cannot create or files it cannot write; rejected slots are listed and are not faults.
    /// <para>
    /// A greybox plan (packs/jam/greybox/greybox-jam.plan.json) plays the first count levels of both forms the greybox
    /// build makes under the pack id, as the odds play them (<see cref="GreyboxSim"/>): each form's lines under its pack
    /// id, and with outDir each form's reports and records under the form's pack id, with every played level's text
    /// ({levelId}.pc-lot, <see cref="LotSimFiles.WriteLevelTexts"/>). A count past a form's length exits 2
    /// before the build; a plan that does not fit the build under the pack id exits 1, as the odds command does.
    /// </para>
    /// </summary>
    internal static class SimCommand
    {
        private const string Usage = "usage: sim <packId> <count> [outDir] [--plan <plan.json>]\n";

        public static int Run(string packText, string countText, string? outDirectory, LotContentPlan plan, TextWriter output)
        {
            if (!PackId.Parse(packText).TryGet(out PackId pack) || !int.TryParse(countText, NumberStyles.None, CultureInfo.InvariantCulture, out int count))
            {
                output.Write(Usage);
                return 2;
            }

            return GreyboxPlan.Of(plan) switch
            {
                GreyboxPlanResult.Read greybox => RunGreybox(pack, count, outDirectory, greybox.Plan, output),
                GreyboxPlanResult.NotGreybox => RunPlanned(pack, count, outDirectory, plan, output),
                _ => throw new InvalidOperationException("GreyboxPlanResult is a closed set."),
            };
        }

        /// <summary>Slots 0..count-1 of the pack as the plan builds them.</summary>
        private static int RunPlanned(PackId pack, int count, string? outDirectory, LotContentPlan plan, TextWriter output)
        {
            if (!LotGrading.HasRoomForIds(pack, count))
            {
                output.Write("the pack id is too long: level ids {packId}-{slot:0000} have at most 64 characters\n");
                return 2;
            }

            if (PlanOption.EndsBefore(plan, count, output))
            {
                return 2;
            }

            if (outDirectory is not null && !CanCreate(outDirectory, output))
            {
                return 2;
            }

            Stopwatch clock = Stopwatch.StartNew();
            SimPack sim;
            try
            {
                sim = LotSim.Run(pack, plan, LotSim.FirstSlots(count), new SimSettings(WorkerCount.EveryProcessor, WithFailCauses: true));
            }
            catch (InvalidOperationException fault)
            {
                output.Write("engine fault: " + fault.Message + "\n");
                return 1;
            }

            foreach (SimSlot slot in sim.Slots)
            {
                output.Write(Line(slot));
            }

            if (outDirectory is not null && !Wrote(sim, outDirectory, output, withEveryLevelText: false))
            {
                return 2;
            }

            output.Write(string.Concat(
                "simulated ", Number(sim.Simulated.Count()), "/", Number(count), ", ",
                clock.ElapsedMilliseconds.ToString(CultureInfo.InvariantCulture), " ms\n"));
            return 0;
        }

        /// <summary>The first count levels of both forms of the greybox build, each form under its own pack id.</summary>
        private static int RunGreybox(PackId pack, int count, string? outDirectory, GreyboxPlan plan, TextWriter output)
        {
            if (!LotGreybox.HasRoomForIds(pack, plan))
            {
                output.Write("the pack id is too long: the forms' level ids {packId}-a-{slot:0000} have at most 64 characters\n");
                return 2;
            }

            if (count > plan.FormLength)
            {
                output.Write(string.Concat(
                    "the greybox plan's forms hold ", Number(plan.FormLength), " levels each: sim plays at most that many of each\n"));
                return 2;
            }

            if (outDirectory is not null && !CanCreate(outDirectory, output))
            {
                return 2;
            }

            Stopwatch clock = Stopwatch.StartNew();
            var forms = new List<SimPack>();
            try
            {
                switch (LotGreybox.Build(pack, plan, WorkerCount.EveryProcessor))
                {
                    case GreyboxResult.Built built:
                        foreach (GreyboxForm form in GreyboxBuild.Forms)
                        {
                            forms.Add(LotSim.Play(GreyboxSim.FormBuild(built.Build, form, count), new SimSettings(WorkerCount.EveryProcessor, WithFailCauses: true)));
                        }

                        break;
                    case GreyboxResult.Misfit:
                        output.Write("the greybox plan does not fit the build under this pack id: run greybox for the slots to change\n");
                        return 1;
                    default:
                        throw new InvalidOperationException("GreyboxResult is a closed set.");
                }
            }
            catch (InvalidOperationException fault)
            {
                output.Write("engine fault: " + fault.Message + "\n");
                return 1;
            }

            foreach (SimPack form in forms)
            {
                output.Write("form " + form.Pack.Value + "\n");
                foreach (SimSlot slot in form.Slots)
                {
                    output.Write(Line(slot));
                }
            }

            foreach (SimPack form in forms)
            {
                if (outDirectory is not null && !Wrote(form, outDirectory, output, withEveryLevelText: true))
                {
                    return 2;
                }
            }

            output.Write(string.Concat(
                "simulated ", Number(count), " levels of each form, ", string.Join(" and ", forms.Select(form => form.Pack.Value)), ", ",
                clock.ElapsedMilliseconds.ToString(CultureInfo.InvariantCulture), " ms\n"));
            return 0;
        }

        /// <summary>Creates the output folder, or says why it cannot.</summary>
        private static bool CanCreate(string directory, TextWriter output)
        {
            try
            {
                Directory.CreateDirectory(directory);
                return true;
            }
            catch (IOException problem)
            {
                return Refused("cannot use the output folder " + directory, problem, output);
            }
            catch (UnauthorizedAccessException problem)
            {
                return Refused("cannot use the output folder " + directory, problem, output);
            }
            catch (ArgumentException problem)
            {
                return Refused("cannot use the output folder " + directory, problem, output);
            }
        }

        /// <summary>
        /// Writes the reports and records, or says why it cannot; on a greybox form, every level's text too, so the bands
        /// command can tie the reports to the form's boards.
        /// </summary>
        private static bool Wrote(SimPack sim, string directory, TextWriter output, bool withEveryLevelText)
        {
            try
            {
                LotSimFiles.Write(sim, directory);
                if (withEveryLevelText)
                {
                    LotSimFiles.WriteLevelTexts(sim, directory);
                }

                return true;
            }
            catch (IOException problem)
            {
                return Refused("cannot write the reports to " + directory, problem, output);
            }
            catch (UnauthorizedAccessException problem)
            {
                return Refused("cannot write the reports to " + directory, problem, output);
            }
        }

        /// <summary>One line for the user, without a stack trace; always false.</summary>
        private static bool Refused(string what, Exception problem, TextWriter output)
        {
            output.Write(what + ": " + problem.Message + "\n");
            return false;
        }

        private static string Line(SimSlot slot) => slot switch
        {
            SimSlot.Simulated level => string.Concat(
                Number(level.Slot.Value).PadLeft(4), "  ", level.Built.Deduction.TryGet(out DeductionGrade.Graded? grade) ? ContractNames.Of(grade.Rung) : "--",
                string.Concat(level.Profiles.Select(profile => "  " + profile.Profile.Name + "=" + Number(profile.WonPerMille.Value))),
                Planner3Line(level),
                "\n"),
            SimSlot.Rejected rejected => Number(rejected.Slot.Value).PadLeft(4) + "  REJECTED  " + rejected.Reason.ToString() + "\n",
            _ => throw new ArgumentOutOfRangeException(nameof(slot), "Unknown sim slot."),
        };

        private static string Planner3Line(SimSlot.Simulated level)
        {
            SimProfileRuns planner3 = level.Profiles.Single(profile => profile.Profile.Id == BotProfileId.Planner3);
            return planner3.Fails == 0
                ? "  p3fails=0"
                : string.Concat(
                    "  p3nearMiss=", Number(PerMille.Of(planner3.NearMisses, planner3.Fails).Value),
                    "  p3late=", Number(PerMille.Of(planner3.LateFails, planner3.Fails).Value));
        }

        private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);
    }
}
