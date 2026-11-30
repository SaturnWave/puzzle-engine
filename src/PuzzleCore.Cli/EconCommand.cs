using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using PuzzleEconomy;

namespace PuzzleCore.Cli
{
    /// <summary>
    /// "econ &lt;settings.json&gt; [outDir]" (P14 item 3): the economy simulator. It loads the settings file and the files it
    /// names from its folder (<see cref="EconomyFiles"/>: the profiles and the odds files the odds command wrote), plays the
    /// base run and the sweeps the settings ask for on every processor (<see cref="EconomyDerivation"/>), and prints the
    /// report: the profiles, the base run per profile, every sweep with its test, and the derived numbers with how each was
    /// reached. With outDir it also writes economy.report.txt (the same text) and economy.base.csv (every metric of the base
    /// run). The output does not depend on the number of processors. Exit code 1 on an engine fault or files it cannot
    /// write; 2 on bad arguments, files that do not load (each problem named), profiles without the one the derivation
    /// reads (<see cref="EconomyDerivation.ReferenceProfile"/>), or an output folder it cannot create, before anything is
    /// simulated.
    /// </summary>
    internal static class EconCommand
    {
        public const string ReportFile = "economy.report.txt";
        public const string BaseFile = "economy.base.csv";

        public static int Run(string settingsPath, string? outDirectory, TextWriter output)
        {
            if (outDirectory is { Length: 0 })
            {
                output.Write("usage: econ <settings.json> [outDir]\n");
                return 2;
            }

            EconomyInputs inputs;
            EconomyRun baseRun;
            EconomyRun sweepRun;
            switch (EconomyFiles.Load(settingsPath))
            {
                case EconomyLoadResult.Loaded loaded:
                    inputs = loaded.Inputs;
                    baseRun = loaded.BaseRun.WithWorkers(Environment.ProcessorCount);
                    sweepRun = loaded.SweepRun.WithWorkers(Environment.ProcessorCount);
                    break;
                case EconomyLoadResult.Refused refused:
                    foreach (string problem in refused.Problems)
                    {
                        output.Write(problem + "\n");
                    }

                    return 2;
                default:
                    throw new InvalidOperationException("EconomyLoadResult is a closed set.");
            }

            if (!EconomyDerivation.HasReferenceProfile(inputs))
            {
                output.Write(settingsPath + ": the profiles have no profile named " + EconomyDerivation.ReferenceProfile + ", whose figures the derivation reads\n");
                return 2;
            }

            if (outDirectory is not null && !CanCreate(outDirectory, output))
            {
                return 2;
            }

            Stopwatch clock = Stopwatch.StartNew();
            Derivation derivation;
            try
            {
                derivation = EconomyDerivation.Run(inputs, baseRun, sweepRun);
            }
            catch (InvalidOperationException fault)
            {
                output.Write("engine fault: " + fault.Message + "\n");
                return 1;
            }

            string report = EconomyReport.Text(inputs, derivation);
            output.Write(report);
            if (outDirectory is not null && !Wrote(outDirectory, report, EconomyReport.BaseCsv(derivation.Base), output))
            {
                return 1;
            }

            output.Write("simulated in " + clock.ElapsedMilliseconds.ToString(CultureInfo.InvariantCulture) + " ms\n");
            return 0;
        }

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

        private static bool Wrote(string directory, string report, string baseCsv, TextWriter output)
        {
            var utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
            try
            {
                File.WriteAllText(Path.Combine(directory, ReportFile), report, utf8);
                File.WriteAllText(Path.Combine(directory, BaseFile), baseCsv, utf8);
                return true;
            }
            catch (IOException problem)
            {
                output.Write("cannot write the report to " + directory + ": " + problem.Message + "\n");
                return false;
            }
            catch (UnauthorizedAccessException problem)
            {
                output.Write("cannot write the report to " + directory + ": " + problem.Message + "\n");
                return false;
            }
        }
    }
}
