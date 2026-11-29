using System;
using System.Collections.Generic;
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
    /// "bench &lt;benchCount&gt; &lt;gateCount&gt; [outDir]" (P9, TC16): measures the first benchCount slots of the bench
    /// pack (<see cref="LotBench"/>) and runs the engineering gate's check of campaign-jam's first gateCount slots
    /// (<see cref="LotGateRun"/>). Per check it prints the node counts at p50, p95 and p99 and the largest, the default
    /// budget with the samples whose largest solve is over it, and this machine's time per node; then the fail screen's
    /// time on a phone <see cref="PhoneSlowdown"/> times slower, the generation rate, and the gate's verdict. With outDir it
    /// writes <see cref="LotBenchFiles"/>' files, creating the folder first so a bad path fails at once. Exit code 0 when
    /// the gate passes, 1 when it does not, 2 on bad arguments or an output folder it cannot make or write.
    /// </summary>
    internal static class BenchCommand
    {
        /// <summary>How much slower the mid-range reference phone (Q45) is assumed to be than this machine; P13 measures it.</summary>
        public const int PhoneSlowdown = 10;

        /// <summary>Q45's aim: the fail screen answers within 250 ms for 95% of fails.</summary>
        public const int FailScreenAimMs = 250;

        /// <summary>The greybox pack: 40 covered and 40 plain levels (Q31).</summary>
        public const int GreyboxLevels = 80;

        private const string Usage = "usage: bench <benchCount> <gateCount> [outDir]\n";

        private static readonly PackId GatePack = PackId.Parse("campaign-jam").TryGet(out PackId pack)
            ? pack
            : throw new InvalidOperationException("The campaign pack id is malformed.");

        public static int Run(string benchText, string gateText, string? outDirectory, TextWriter output)
        {
            if (!TryCount(benchText, out int benchCount) || !TryCount(gateText, out int gateCount))
            {
                output.Write(Usage);
                return 2;
            }

            if (outDirectory is not null && !CanCreate(outDirectory, output))
            {
                return 2;
            }

            Stopwatch clock = Stopwatch.StartNew();
            BenchBuild build = LotBench.Build(benchCount);
            output.Write(string.Concat(
                "bench ", LotBenchPlan.Pack.Value, ": ", Number(build.Slots), " slots, built ", Number(build.Levels.Count),
                ", rejected ", Number(build.Rejected.Count), ", ", Milliseconds(clock), " ms\n"));

            clock.Restart();
            ReadOnlyArray<BenchFail> fails = LotBench.FailsOf(build.Levels);
            output.Write("fail positions: " + Number(fails.Count) + ", " + Milliseconds(clock) + " ms\n");

            var timed = new List<TimedCheck>
            {
                Time(BenchCheck.PeakPar, () => LotBench.PeakParSamples(build.Levels)),
                Time(BenchCheck.Grade, () => LotBench.GradeSamples(build.Levels)),
                Time(BenchCheck.Uniqueness, () => LotBench.UniquenessSamples(build.Levels)),
                Time(BenchCheck.NearMiss, () => LotBench.NearMissSamples(fails)),
                Time(BenchCheck.RewindReach, () => LotBench.RewindReachSamples(fails)),
                Time(BenchCheck.FailCause, () => LotBench.FailCauseSamples(fails)),
            };
            output.Write("check          samples       p50       p95       p99       max    budget  over  ns/node\n");
            foreach (TimedCheck check in timed)
            {
                output.Write(Row(check));
            }

            bool screenFits = WriteFailScreen(timed, output);

            clock.Restart();
            ReadOnlyArray<PackSlot> slots = LotGateRun.Build(GatePack, gateCount);
            long buildTicks = clock.Elapsed.Ticks;
            GateRun gate = LotGateRun.Check(GatePack, slots);
            output.Write(GateLines(gate, buildTicks));

            if (outDirectory is not null && !Wrote(timed, fails, outDirectory, output))
            {
                return 2;
            }

            bool budgetsHold = timed.All(BudgetHolds);
            bool passed = budgetsHold && screenFits && gate.Passed;
            output.Write("engineering gate: " + (passed ? "passed" : "failed") + "\n");
            return passed ? 0 : 1;
        }

        private static bool TryCount(string text, out int count) =>
            int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out count);

        /// <summary>
        /// Measures the check twice and times the second pass: the first compiles and warms the code, which would otherwise
        /// dominate the time of a cheap check. Both passes give the same samples, as node counts never depend on time.
        /// </summary>
        private static TimedCheck Time(BenchCheck check, Func<ReadOnlyArray<BenchSample>> measure)
        {
            measure();
            Stopwatch clock = Stopwatch.StartNew();
            ReadOnlyArray<BenchSample> samples = measure();
            return new TimedCheck(check, samples, clock.Elapsed.Ticks);
        }

        /// <summary>The p99 of the largest single solve stays within the check's default budget, and nothing ran out.</summary>
        private static bool BudgetHolds(TimedCheck check) =>
            !check.Samples.Any(sample => sample.RanOut)
            && (!NodePercentiles.Of(check.Samples.Select(sample => sample.LargestSolve)).TryGet(out NodePercentiles? largest)
                || largest.P99.Value <= LotBench.DefaultBudgetFor(check.Check).Nodes);

        private static string Row(TimedCheck check)
        {
            int budget = LotBench.DefaultBudgetFor(check.Check).Nodes;
            int over = check.Samples.Count(sample => sample.RanOut || sample.LargestSolve.Value > budget);
            string name = LotBench.NameOf(check.Check).PadRight(13);
            if (!NodePercentiles.Of(check.Samples.Select(sample => sample.Nodes)).TryGet(out NodePercentiles? nodes))
            {
                return name + "        0\n";
            }

            return string.Concat(
                name, Number(nodes.Samples).PadLeft(9), Number(nodes.P50.Value).PadLeft(10), Number(nodes.P95.Value).PadLeft(10),
                Number(nodes.P99.Value).PadLeft(10), Number(nodes.Max.Value).PadLeft(10), Number(budget).PadLeft(10), Number(over).PadLeft(6),
                Decimal(check.PicosecondsPerNode, 1000).PadLeft(9), "\n");
        }

        /// <summary>
        /// The fail screen's answer time on the phone, per fail position: its near miss and rewind reach (and, below, the fail
        /// cause too) at this machine's time per node, times the slowdown. Fits when the p95 without the cause is within Q45's aim.
        /// </summary>
        private static bool WriteFailScreen(IReadOnlyList<TimedCheck> timed, TextWriter output)
        {
            TimedCheck nearMiss = timed.Single(check => check.Check == BenchCheck.NearMiss);
            TimedCheck rewindReach = timed.Single(check => check.Check == BenchCheck.RewindReach);
            TimedCheck failCause = timed.Single(check => check.Check == BenchCheck.FailCause);
            if (nearMiss.Samples.Count == 0)
            {
                output.Write("fail screen: no fail positions\n");
                return true;
            }

            List<long> screen = PhoneMicroseconds(nearMiss, rewindReach, Option.None<TimedCheck>());
            List<long> withCause = PhoneMicroseconds(nearMiss, rewindReach, Option.Some(failCause));
            long p95 = NodePercentiles.NearestRank(screen, 950);
            output.Write(string.Concat(
                "fail screen (near miss and rewind reach) on a phone ", Number(PhoneSlowdown), " times slower: p95 ", Decimal(p95, 1000),
                " ms, p99 ", Decimal(NodePercentiles.NearestRank(screen, 990), 1000), " ms (aim: ", Number(FailScreenAimMs), " ms for 95% of fails)\n",
                "with the fail cause too: p95 ", Decimal(NodePercentiles.NearestRank(withCause, 950), 1000),
                " ms, p99 ", Decimal(NodePercentiles.NearestRank(withCause, 990), 1000), " ms\n"));
            return p95 <= FailScreenAimMs * 1000L;
        }

        /// <summary>Each fail position's answer time on the phone in microseconds, sorted ascending.</summary>
        private static List<long> PhoneMicroseconds(TimedCheck nearMiss, TimedCheck rewindReach, Option<TimedCheck> failCause)
        {
            long nearMissNode = nearMiss.PicosecondsPerNode;
            long rewindReachNode = rewindReach.PicosecondsPerNode;
            bool withCause = failCause.TryGet(out TimedCheck? cause);
            long causeNode = withCause ? cause!.PicosecondsPerNode : 0;
            var times = new List<long>();
            for (int index = 0; index < nearMiss.Samples.Count; index++)
            {
                long picoseconds = (nearMiss.Samples[index].Nodes.Value * nearMissNode) + (rewindReach.Samples[index].Nodes.Value * rewindReachNode);
                if (withCause)
                {
                    picoseconds += cause!.Samples[index].Nodes.Value * causeNode;
                }

                times.Add(picoseconds * PhoneSlowdown / 1_000_000);
            }

            return times.OrderBy(time => time).ToList();
        }

        private static string GateLines(GateRun gate, long buildTicks)
        {
            long microsecondsPerLevel = gate.Built == 0 ? 0 : buildTicks / 10 / gate.Built;
            return string.Concat(
                "gate ", gate.Pack.Value, ": ", Number(gate.Slots), " slots, built ", Number(gate.Built), " (", Number(gate.Covered), " covered), ",
                Number((int)(buildTicks / TimeSpan.TicksPerMillisecond)), " ms, ", Decimal(microsecondsPerLevel, 1000), " ms a level, the greybox pack's ",
                Number(GreyboxLevels), " levels in ", Decimal(microsecondsPerLevel * GreyboxLevels, 1000), " ms\n",
                "loader rejects ", Number(gate.LoaderRejects), ", Multiple ", Number(gate.Multiple), ", other uniqueness answers ", Number(gate.OtherUniqueness),
                ", par paths that do not win ", Number(gate.LosingParPaths), ", PeakPar mismatches ", Number(gate.PeakParMismatches), "\n");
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

        /// <summary>Writes the samples and the fail records, or says why it cannot.</summary>
        private static bool Wrote(IReadOnlyList<TimedCheck> timed, IReadOnlyList<BenchFail> fails, string directory, TextWriter output)
        {
            try
            {
                LotBenchFiles.Write(timed.SelectMany(check => check.Samples).ToList(), fails, directory);
                return true;
            }
            catch (IOException problem)
            {
                return Refused("cannot write the bench files to " + directory, problem, output);
            }
            catch (UnauthorizedAccessException problem)
            {
                return Refused("cannot write the bench files to " + directory, problem, output);
            }
        }

        /// <summary>One line for the user, without a stack trace; always false.</summary>
        private static bool Refused(string what, Exception problem, TextWriter output)
        {
            output.Write(what + ": " + problem.Message + "\n");
            return false;
        }

        private static string Milliseconds(Stopwatch clock) => clock.ElapsedMilliseconds.ToString(CultureInfo.InvariantCulture);

        private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

        /// <summary>The value divided by the scale, with one decimal, rounded down: 12345 at 1000 is "12.3".</summary>
        private static string Decimal(long value, int scale) => string.Concat(
            (value / scale).ToString(CultureInfo.InvariantCulture), ".", (value % scale * 10 / scale).ToString(CultureInfo.InvariantCulture));

        /// <summary>A check's samples and the time this machine took to measure them.</summary>
        private sealed record TimedCheck(BenchCheck Check, ReadOnlyArray<BenchSample> Samples, long ElapsedTicks)
        {
            /// <summary>This machine's time per node in picoseconds; 0 when the check visited no node.</summary>
            public long PicosecondsPerNode
            {
                get
                {
                    long nodes = Samples.Sum(sample => (long)sample.Nodes.Value);
                    return nodes == 0 ? 0 : ElapsedTicks * 100_000 / nodes;
                }
            }
        }
    }
}
