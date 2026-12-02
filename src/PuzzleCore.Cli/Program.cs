using System;
using PuzzleCore.Jam;

namespace PuzzleCore.Cli
{
    internal static class Program
    {
        private const string Usage = "usage:\n  PuzzleCore.Cli demo\n  PuzzleCore.Cli replay <level.pc-lot> <record.json>\n  PuzzleCore.Cli validate [--pack <pack.json>]... <record.json>...\n  PuzzleCore.Cli gen <packId> <count> [outDir] [--plan <plan.json>]\n  PuzzleCore.Cli sim <packId> <count> [outDir] [--plan <plan.json>]\n  PuzzleCore.Cli rungs <packPrefix> <packCount> <slotCount> [--plan <plan.json>]\n  PuzzleCore.Cli bench <benchCount> <gateLevels> [outDir] [--plan <plan.json>]\n  PuzzleCore.Cli greybox <packId> [outDir] [--plan <plan.json>]\n  PuzzleCore.Cli odds <packId> <outDir> [--plan <plan.json>]\n  PuzzleCore.Cli econ <settings.json> [outDir]\n  PuzzleCore.Cli bands <packId> <simDir> <formsDir> [outDir]\n";

        private static int Main(string[] arguments)
        {
            if (arguments.Length == 1 && arguments[0] == "demo")
            {
                return DemoCommand.Run(Console.In, Console.Out);
            }

            if (arguments.Length == 3 && arguments[0] == "replay")
            {
                return ReplayCommand.Run(arguments[1], arguments[2], Console.Out);
            }

            if (arguments.Length >= 2 && arguments[0] == "validate")
            {
                return ValidateCommand.Run(arguments[1..], Console.Out);
            }

            if ((arguments.Length == 2 || arguments.Length == 3) && arguments[0] == "econ")
            {
                return EconCommand.Run(arguments[1], arguments.Length == 3 ? arguments[2] : null, Console.Out);
            }

            if ((arguments.Length == 4 || arguments.Length == 5) && arguments[0] == "bands")
            {
                return BandsCommand.Run(arguments[1], arguments[2], arguments[3], arguments.Length == 5 ? arguments[4] : null, Console.Out);
            }

            if (arguments.Length >= 1 && PlanOption.TrySplit(arguments[1..], out string[] rest, out Option<string> planFile))
            {
                bool fits = arguments[0] switch
                {
                    "gen" or "sim" or "bench" => rest.Length == 2 || rest.Length == 3,
                    "greybox" => rest.Length == 1 || rest.Length == 2,
                    "odds" => rest.Length == 2,
                    "rungs" => rest.Length == 3,
                    _ => false,
                };
                if (fits)
                {
                    return RunPlanned(arguments[0], rest, planFile);
                }
            }

            Console.Error.Write(Usage);
            return 2;
        }

        /// <summary>gen, sim, greybox, odds, rungs or bench, with their content plan (<see cref="PlanOption"/>); exit code 2 when it gives none.</summary>
        private static int RunPlanned(string command, string[] arguments, Option<string> planFile)
        {
            if (!PlanOption.Load(planFile, Console.Out).TryGet(out LotContentPlan? plan))
            {
                return 2;
            }

            string? outDirectory = arguments.Length == 3 ? arguments[2] : null;
            return command switch
            {
                "gen" => GenCommand.Run(arguments[0], arguments[1], outDirectory, plan, Console.Out),
                "sim" => SimCommand.Run(arguments[0], arguments[1], outDirectory, plan, Console.Out),
                "bench" => BenchCommand.Run(arguments[0], arguments[1], outDirectory, plan, Console.Out),
                "greybox" => GreyboxCommand.Run(arguments[0], arguments.Length == 2 ? arguments[1] : null, plan, Console.Out),
                "odds" => OddsCommand.Run(arguments[0], arguments[1], plan, Console.Out),
                "rungs" => RungsCommand.Run(arguments[0], arguments[1], arguments[2], plan, Console.Out),
                _ => throw new ArgumentOutOfRangeException(nameof(command), command, "Not a command that builds from a plan."),
            };
        }
    }
}
