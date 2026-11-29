using System;

namespace PuzzleCore.Cli
{
    internal static class Program
    {
        private const string Usage = "usage:\n  PuzzleCore.Cli demo\n  PuzzleCore.Cli replay <level.pc-lot> <record.json>\n  PuzzleCore.Cli validate [--pack <pack.json>]... <record.json>...\n  PuzzleCore.Cli gen <packId> <count> [outDir]\n  PuzzleCore.Cli sim <packId> <count> [outDir]\n  PuzzleCore.Cli rungs <packPrefix> <packCount> <slotCount>\n  PuzzleCore.Cli bench <benchCount> <gateLevels> [outDir]\n";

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

            if ((arguments.Length == 3 || arguments.Length == 4) && arguments[0] == "gen")
            {
                return GenCommand.Run(arguments[1], arguments[2], arguments.Length == 4 ? arguments[3] : null, Console.Out);
            }

            if ((arguments.Length == 3 || arguments.Length == 4) && arguments[0] == "sim")
            {
                return SimCommand.Run(arguments[1], arguments[2], arguments.Length == 4 ? arguments[3] : null, Console.Out);
            }

            if (arguments.Length == 4 && arguments[0] == "rungs")
            {
                return RungsCommand.Run(arguments[1], arguments[2], arguments[3], Console.Out);
            }

            if ((arguments.Length == 3 || arguments.Length == 4) && arguments[0] == "bench")
            {
                return BenchCommand.Run(arguments[1], arguments[2], arguments.Length == 4 ? arguments[3] : null, Console.Out);
            }

            Console.Error.Write(Usage);
            return 2;
        }
    }
}
