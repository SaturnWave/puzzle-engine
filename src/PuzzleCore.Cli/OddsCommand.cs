using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using PuzzleCore.Gen;
using PuzzleCore.Jam;
using PuzzleCore.Randomness;
using PuzzleCore.Records;

namespace PuzzleCore.Cli
{
    /// <summary>
    /// "odds &lt;packId&gt; &lt;outDir&gt; [--plan &lt;plan.json&gt;]" (P14 item 3): the bots' odds on a pack's levels for the
    /// economy simulator (<see cref="LotOdds"/>), written as {packId}.odds.csv (<see cref="LotOddsCsv"/>). A greybox plan
    /// (packs/jam/greybox/greybox-jam.plan.json) gives both forms, one file each under the forms' pack ids; any other plan
    /// gives its every slot, so it needs an end (packs/jam/campaign-jam.plan.json has 1,100 slots). It prints one line per
    /// level with each profile's Won per mille. Exit code 1 on an engine fault, a greybox plan that does not fit the build,
    /// or files it cannot write; 2 on bad arguments, a plan without an end or an output folder it cannot create, before
    /// any bot plays.
    /// </summary>
    internal static class OddsCommand
    {
        private const string Usage = "usage: odds <packId> <outDir> [--plan <plan.json>]\n";

        public static int Run(string packText, string outDirectory, LotContentPlan plan, TextWriter output)
        {
            if (!PackId.Parse(packText).TryGet(out PackId pack) || outDirectory.Length == 0)
            {
                output.Write(Usage);
                return 2;
            }

            if (!CanCreate(outDirectory, output))
            {
                return 2;
            }

            return GreyboxPlan.Of(plan) switch
            {
                GreyboxPlanResult.Read greybox => RunGreybox(pack, greybox.Plan, outDirectory, output),
                GreyboxPlanResult.NotGreybox => RunPlanned(pack, plan, outDirectory, output),
                _ => throw new InvalidOperationException("GreyboxPlanResult is a closed set."),
            };
        }

        /// <summary>Every slot of a plan with an end, played as the pack holds them.</summary>
        private static int RunPlanned(PackId pack, LotContentPlan plan, string outDirectory, TextWriter output)
        {
            if (!plan.Length.TryGet(out int length))
            {
                output.Write("the plan runs on without end: odds plays a plan's every slot, so give it one with an end, or a greybox plan\n");
                return 2;
            }

            if (!LotGrading.HasRoomForIds(pack, length))
            {
                output.Write("the pack id is too long: level ids {packId}-{slot:0000} have at most 64 characters\n");
                return 2;
            }

            Stopwatch clock = Stopwatch.StartNew();
            ReadOnlyArray<LevelOdds> odds;
            try
            {
                odds = LotOdds.Of(LotOdds.LevelsOf(LotSim.Build(pack, plan, LotSim.FirstSlots(length))), WorkerCount.EveryProcessor);
            }
            catch (InvalidOperationException fault)
            {
                output.Write("engine fault: " + fault.Message + "\n");
                return 1;
            }

            return Written(new[] { (pack, odds) }, outDirectory, clock, output);
        }

        /// <summary>Both forms of a greybox build, each under its form's pack id.</summary>
        private static int RunGreybox(PackId pack, GreyboxPlan plan, string outDirectory, TextWriter output)
        {
            if (!LotGreybox.HasRoomForIds(pack, plan))
            {
                output.Write("the pack id is too long: the forms' level ids {packId}-a-{slot:0000} have at most 64 characters\n");
                return 2;
            }

            Stopwatch clock = Stopwatch.StartNew();
            var forms = new List<(PackId Pack, ReadOnlyArray<LevelOdds> Odds)>();
            try
            {
                switch (LotGreybox.Build(pack, plan, WorkerCount.EveryProcessor))
                {
                    case GreyboxResult.Built built:
                        foreach (GreyboxForm form in GreyboxBuild.Forms)
                        {
                            forms.Add((built.Build.FormPack(form), LotOdds.Of(LotOdds.LevelsOf(built.Build, form), WorkerCount.EveryProcessor)));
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

            return Written(forms, outDirectory, clock, output);
        }

        /// <summary>Prints each level's line, writes each pack's file and the closing line; exit code 1 when a file cannot be written.</summary>
        private static int Written(IEnumerable<(PackId Pack, ReadOnlyArray<LevelOdds> Odds)> packs, string outDirectory, Stopwatch clock, TextWriter output)
        {
            var files = new List<string>();
            foreach ((PackId pack, ReadOnlyArray<LevelOdds> odds) in packs)
            {
                foreach (LevelOdds level in odds)
                {
                    output.Write(Line(level));
                }

                try
                {
                    files.Add(LotOddsCsv.WriteFile(pack, odds, outDirectory));
                }
                catch (IOException problem)
                {
                    output.Write("cannot write the odds to " + outDirectory + ": " + problem.Message + "\n");
                    return 1;
                }
                catch (UnauthorizedAccessException problem)
                {
                    output.Write("cannot write the odds to " + outDirectory + ": " + problem.Message + "\n");
                    return 1;
                }
            }

            output.Write(string.Concat("wrote ", string.Join(", ", files), ", ", clock.ElapsedMilliseconds.ToString(CultureInfo.InvariantCulture), " ms\n"));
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
                output.Write("cannot use the output folder " + directory + ": " + problem.Message + "\n");
                return false;
            }
            catch (UnauthorizedAccessException problem)
            {
                output.Write("cannot use the output folder " + directory + ": " + problem.Message + "\n");
                return false;
            }
            catch (ArgumentException problem)
            {
                output.Write("cannot use the output folder " + directory + ": " + problem.Message + "\n");
                return false;
            }
        }

        private static string Line(LevelOdds level) => string.Concat(
            Number(level.Number).PadLeft(4), "  ", level.Id.Value, "  ", ContractNames.Of(level.Kind),
            string.Concat(level.Profiles.Select(profile => "  " + profile.Profile.Name + "=" + Number(PerMille.Of(profile.Won, profile.Runs).Value))),
            "\n");

        private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);
    }
}
