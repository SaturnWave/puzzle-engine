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
    /// "bench &lt;benchCount&gt; &lt;gateCount&gt; [outDir] [--plan &lt;plan.json&gt;]" (P9, TC16): measures the first
    /// benchCount slots of the bench pack (<see cref="LotBench"/>) and runs the engineering gate's check of campaign-jam's
    /// first gateCount slots under the content plan (the golden plan without the option, <see cref="PlanOption"/>; its bot
    /// gates played, P10) (<see cref="LotGateRun"/>), then prints <see cref="BenchVerdict"/>'s judgement. Per check it
    /// prints the node counts at p50, p95 and p99 and the largest, the default budget with the samples over it, and this
    /// machine's time per node; then the fail screen's time on the phone, the generation rate, and the gate's verdict.
    /// With outDir it writes <see cref="LotBenchFiles"/>' files, creating the folder first so a bad path fails at once.
    /// Exit code 0 when the gate passes, 1 when it does not, 2 on bad arguments, a gate count past the plan's end or an
    /// output folder it cannot make or write. Only the times vary between runs.
    /// </summary>
    internal static class BenchCommand
    {
        /// <summary>The greybox pack: 40 covered and 40 plain levels (Q31).</summary>
        private const int GreyboxLevels = 80;

        private const string Usage = "usage: bench <benchCount> <gateCount> [outDir] [--plan <plan.json>]\n";

        private static readonly PackId GatePack = PackId.Parse("campaign-jam").TryGet(out PackId pack)
            ? pack
            : throw new InvalidOperationException("The campaign pack id is malformed.");

        public static int Run(string benchText, string gateText, string? outDirectory, LotContentPlan plan, TextWriter output)
        {
            if (!TryCount(benchText, out int benchCount) || !TryCount(gateText, out int gateCount))
            {
                output.Write(Usage);
                return 2;
            }

            if (PlanOption.EndsBefore(plan, gateCount, output))
            {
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

            var timed = new List<TimedSamples>
            {
                Time(BenchCheck.PeakPar, () => LotBench.PeakParSamples(build.Levels)),
                Time(BenchCheck.Grade, () => LotBench.GradeSamples(build.Levels)),
                Time(BenchCheck.Uniqueness, () => LotBench.UniquenessSamples(build.Levels)),
                Time(BenchCheck.NearMiss, () => LotBench.NearMissSamples(fails)),
                Time(BenchCheck.RewindReach, () => LotBench.RewindReachSamples(fails)),
                Time(BenchCheck.FailCause, () => LotBench.FailCauseSamples(fails)),
            };
            output.Write("check          samples       p50       p95       p99       max    budget  over  ns/node\n");
            foreach (TimedSamples check in timed)
            {
                output.Write(Row(check));
            }

            bool screenFits = WriteFailScreen(timed, output);

            clock.Restart();
            ReadOnlyArray<PackSlot> slots;
            try
            {
                slots = LotGateRun.Build(GatePack, plan, gateCount);
            }
            catch (InvalidOperationException fault)
            {
                // The bot gates play the bots while the gate run's slots are built (P10); a run that breaks the engine's rules says where.
                output.Write("engine fault: " + fault.Message + "\n");
                return 1;
            }

            long buildTicks = clock.Elapsed.Ticks;
            GateRun gate = LotGateRun.Check(GatePack, slots);
            output.Write(GateLines(gate, buildTicks));

            if (outDirectory is not null && !Wrote(timed, fails, outDirectory, output))
            {
                return 2;
            }

            bool passed = BenchVerdict.Passed(timed, screenFits, gate);
            output.Write("engineering gate: " + (passed ? "passed" : "failed") + "\n");
            return passed ? 0 : 1;
        }

        private static bool TryCount(string text, out int count) =>
            int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out count);

        /// <summary>
        /// Measures the check twice and times the second pass: the first compiles and warms the code, which would otherwise
        /// dominate the time of a cheap check. Both passes give the same samples, as node counts never depend on time.
        /// </summary>
        private static TimedSamples Time(BenchCheck check, Func<ReadOnlyArray<BenchSample>> measure)
        {
            measure();
            Stopwatch clock = Stopwatch.StartNew();
            ReadOnlyArray<BenchSample> samples = measure();
            return TimedSamples.Of(check, samples, clock.Elapsed.Ticks);
        }

        private static string Row(TimedSamples check)
        {
            string name = LotBench.NameOf(check.Check).PadRight(13);
            if (!NodePercentiles.Of(check.Samples.Select(sample => sample.Nodes)).TryGet(out NodePercentiles? nodes))
            {
                return name + "        0\n";
            }

            return string.Concat(
                name, Number(nodes.Samples).PadLeft(9), Number(nodes.P50.Value).PadLeft(10), Number(nodes.P95.Value).PadLeft(10),
                Number(nodes.P99.Value).PadLeft(10), Number(nodes.Max.Value).PadLeft(10), Number(LotBench.DefaultBudgetFor(check.Check).Nodes).PadLeft(10),
                Number(BenchVerdict.OverBudget(check.Check, check.Samples)).PadLeft(6), Decimal(check.PicosecondsPerNode, 1000).PadLeft(9), "\n");
        }

        /// <summary>The fail screen's answer time on the phone, without and with the fail cause; true when it fits Q45.</summary>
        private static bool WriteFailScreen(IReadOnlyList<TimedSamples> timed, TextWriter output)
        {
            TimedSamples nearMiss = timed.Single(check => check.Check == BenchCheck.NearMiss);
            TimedSamples rewindReach = timed.Single(check => check.Check == BenchCheck.RewindReach);
            TimedSamples failCause = timed.Single(check => check.Check == BenchCheck.FailCause);
            if (nearMiss.Samples.Count == 0)
            {
                output.Write("fail screen: no fail positions\n");
                return true;
            }

            IReadOnlyList<long> screen = BenchVerdict.PhoneMicroseconds(nearMiss, rewindReach, Option.None<TimedSamples>(), BenchVerdict.PhoneSlowdown);
            IReadOnlyList<long> withCause = BenchVerdict.PhoneMicroseconds(nearMiss, rewindReach, Option.Some(failCause), BenchVerdict.PhoneSlowdown);
            output.Write(string.Concat(
                "fail screen (near miss and rewind reach) on a phone ", Number(BenchVerdict.PhoneSlowdown), " times slower: p95 ",
                Percentile(screen, 950), " ms, p99 ", Percentile(screen, 990), " ms (aim: ", Number(BenchVerdict.FailScreenAimMs), " ms for 95% of fails)\n",
                "with the fail cause too: p95 ", Percentile(withCause, 950), " ms, p99 ", Percentile(withCause, 990), " ms\n"));
            return BenchVerdict.ScreenFits(screen);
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
        private static bool Wrote(IReadOnlyList<TimedSamples> timed, IReadOnlyList<BenchFail> fails, string directory, TextWriter output)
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

        private static string Percentile(IReadOnlyList<long> microseconds, int perMille) => Decimal(NodePercentiles.NearestRank(microseconds, perMille), 1000);

        private static string Milliseconds(Stopwatch clock) => clock.ElapsedMilliseconds.ToString(CultureInfo.InvariantCulture);

        private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

        /// <summary>The value divided by the scale, with one decimal, rounded down: 12345 at 1000 is "12.3".</summary>
        private static string Decimal(long value, int scale) => string.Concat(
            (value / scale).ToString(CultureInfo.InvariantCulture), ".", (value % scale * 10 / scale).ToString(CultureInfo.InvariantCulture));
    }
}
