using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using PuzzleCore.Gen;
using PuzzleCore.Jam;
using PuzzleCore.Play;
using PuzzleCore.Randomness;

namespace PuzzleCore.Cli
{
    /// <summary>
    /// "bench &lt;benchCount&gt; &lt;gateLevels&gt; [outDir] [--plan &lt;plan.json&gt;]" (P9, TC16): measures the first
    /// benchCount slots of the bench pack (<see cref="LotBench"/>), times the fail screen at each fail position and with
    /// both its solves run out, runs the engineering gate's check of campaign-jam's first gateLevels levels under the content
    /// plan (the golden plan without the option, <see cref="PlanOption"/>; its bot gates played, P10)
    /// (<see cref="LotGateRun"/>), timing each slot's build for the greybox estimate, and prints
    /// <see cref="BenchVerdict"/>'s judgement. With outDir it writes <see cref="LotBenchFiles"/>' files, creating the folder
    /// first so a bad path fails at once. Exit code 0 when the gate passes, 1 when it fails, the run is too small to judge
    /// it or a gate's bot run breaks the engine's rules, 2 on bad arguments, a plan with fewer slots than gateLevels or an
    /// output folder it cannot make or write. Only the times vary between runs; each fail screen and each overrun is timed
    /// as the fastest of <see cref="TimingRuns"/> runs after one that warms it, so a stall on the PC does not count as the
    /// phone's time.
    /// </summary>
    internal static class BenchCommand
    {
        private const int TimingRuns = 3;

        private const string Usage = "usage: bench <benchCount> <gateLevels> [outDir] [--plan <plan.json>]\n";

#if DEBUG
        private const string BuildKind = "debug";
#else
        private const string BuildKind = "release";
#endif

        private static readonly PackId GatePack = PackId.Parse("campaign-jam").TryGet(out PackId pack)
            ? pack
            : throw new InvalidOperationException("The campaign pack id is malformed.");

        public static int Run(string benchText, string gateText, string? outDirectory, LotContentPlan plan, TextWriter output)
        {
            if (!TryCount(benchText, out int benchCount) || !TryCount(gateText, out int gateLevels))
            {
                output.Write(Usage);
                return 2;
            }

            if (PlanOption.EndsBefore(plan, gateLevels, output))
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
                ", rejected ", Number(build.Rejected.Count), ", ", Milliseconds(clock), " ms (a ", BuildKind, " build)\n"));
            output.Write("builder at the caps: " + BudgetText(build.Budgets) + "\n");

            clock.Restart();
            ReadOnlyArray<BenchFail> fails = LotBench.FailsOf(build.Levels);
            output.Write("fail positions: " + Number(fails.Count) + ", " + Milliseconds(clock) + " ms\n");

            ReadOnlyArray<TimedSamples> timed = ReadOnlyArray.Of(
                Time(BenchCheck.PeakPar, () => LotBench.PeakParSamples(build.Levels)),
                Time(BenchCheck.Grade, () => LotBench.GradeSamples(build.Levels)),
                Time(BenchCheck.Uniqueness, () => LotBench.UniquenessSamples(build.Levels)),
                Time(BenchCheck.NearMiss, () => LotBench.NearMissSamples(fails)),
                Time(BenchCheck.RewindReach, () => LotBench.RewindReachSamples(fails)),
                Time(BenchCheck.FailCause, () => LotBench.FailCauseSamples(fails)));
            output.Write("check          samples     p50     p95     p99     max  (nodes of all solves)  solve p99  budget  over  ns/node\n");
            foreach (TimedSamples check in timed)
            {
                output.Write(Row(check));
            }

            ReadOnlyArray<long> screen = ScreenTimes(fails, withCause: false);
            ReadOnlyArray<long> withCause = ScreenTimes(fails, withCause: true);
            Option<long> worst = BenchVerdict.WorstScreenMicroseconds(
                OverrunTicks(LotBench.OverrunsOf(build.Levels, LotBudgets.NearMiss)),
                OverrunTicks(LotBench.OverrunsOf(build.Levels, LotBudgets.RewindReach)));
            output.Write(ScreenLines(screen, withCause, worst));

            int fallbackCases = LotBench.RewindFallbackCases(fails, LotBudgets.RewindReach);
            output.Write("rewind fallback: needed at " + Number(fallbackCases) + " of " + Number(fails.Count) + " fail positions\n");

            var slotTimes = new List<TimedSlot>();
            ReadOnlyArray<PackSlot> slots;
            try
            {
                slots = LotGateRun.UntilBuilt(TimedBuilds(LotGateRun.Slots(GatePack, plan), slotTimes), gateLevels);
            }
            catch (InvalidOperationException fault)
            {
                // The bot gates play the bots while the gate run's slots are built (P10); a run that breaks the engine's rules says where.
                output.Write("engine fault: " + fault.Message + "\n");
                return 1;
            }

            GateRun gate = LotGateRun.Check(GatePack, slots);
            Option<GreyboxEstimate> greybox = GreyboxEstimate.Of(slotTimes, plan);
            output.Write(GateLines(gate, slotTimes.Sum(slot => slot.Ticks), greybox));

            if (outDirectory is not null && !Wrote(timed, fails, outDirectory, output))
            {
                return 2;
            }

            BenchJudgement judgement = BenchVerdict.Judge(new BenchEvidence(build, timed, fails.Count, screen, worst, fallbackCases, gate, greybox));
            output.Write("engineering gate: " + Verdict(judgement) + "\n");
            return judgement is BenchJudgement.Passed ? 0 : 1;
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

        /// <summary>The fastest of <see cref="TimingRuns"/> timed runs of the work, in ticks of 100 ns, after one run that warms it.</summary>
        private static long FastestTicks(Action work)
        {
            work();
            long fastest = long.MaxValue;
            for (int run = 0; run < TimingRuns; run++)
            {
                Stopwatch clock = Stopwatch.StartNew();
                work();
                fastest = Math.Min(fastest, clock.Elapsed.Ticks);
            }

            return fastest;
        }

        /// <summary>
        /// Each fail position's fail screen as the phone runs it, timed alone: the near miss and the rewind reach with their
        /// default budgets, and with the fail cause too. Phone microseconds, in fail order.
        /// </summary>
        private static ReadOnlyArray<long> ScreenTimes(IReadOnlyList<BenchFail> fails, bool withCause) =>
            ReadOnlyArray.CopyOf(fails.Select(fail => BenchVerdict.PhoneMicroseconds(FastestTicks(() => AnswerTheScreen(fail, withCause)))));

        private static void AnswerTheScreen(BenchFail fail, bool withCause)
        {
            LotLevel level = fail.Level.Built.Level;
            var solver = new LotPositionSolver(level);
            FailAnalysis.NearMissOf(fail.Attempt, solver, LotBudgets.NearMiss);
            FailAnalysis.RewindReachOf(fail.Attempt, solver, LotBudgets.RewindReach);
            if (withCause)
            {
                FailAnalysis.CauseOf(fail.Attempt, solver, new LotHiddenMoveCheck(level), LotBudgets.FailCausePerEntry);
            }
        }

        /// <summary>Each overrun's full-level solve, which uses its whole budget, timed alone in ticks of 100 ns.</summary>
        private static ReadOnlyArray<long> OverrunTicks(IReadOnlyList<BenchOverrun> overruns) =>
            ReadOnlyArray.CopyOf(overruns.Select(overrun => FastestTicks(() => LotSolver.Solve(overrun.Level.Built.Level, overrun.Bays, overrun.Budget))));

        /// <summary>The slots as they are read, each with the time its build took.</summary>
        private static IEnumerable<PackSlot> TimedBuilds(IEnumerable<PackSlot> slots, List<TimedSlot> times)
        {
            using IEnumerator<PackSlot> next = slots.GetEnumerator();
            while (true)
            {
                Stopwatch clock = Stopwatch.StartNew();
                if (!next.MoveNext())
                {
                    yield break;
                }

                times.Add(new TimedSlot(next.Current, clock.Elapsed.Ticks));
                yield return next.Current;
            }
        }

        private static string Row(TimedSamples check)
        {
            string name = LotBench.NameOf(check.Check).PadRight(13);
            if (!NodePercentiles.Of(check.Samples.Select(sample => sample.Nodes)).TryGet(out NodePercentiles? nodes)
                || !NodePercentiles.Of(check.Samples.Select(sample => sample.LargestSolve)).TryGet(out NodePercentiles? solves))
            {
                return name + "        0\n";
            }

            string perNode = check.PicosecondsPerNode.TryGet(out long picoseconds) ? Decimal(picoseconds, 1000) : "-";
            return string.Concat(
                name, Number(nodes.Samples).PadLeft(9), Number(nodes.P50.Value).PadLeft(8), Number(nodes.P95.Value).PadLeft(8),
                Number(nodes.P99.Value).PadLeft(8), Number(nodes.Max.Value).PadLeft(8), Number(solves.P99.Value).PadLeft(34),
                Number(LotBench.DefaultBudgetFor(check.Check).Nodes).PadLeft(8), Number(BenchVerdict.OverBudget(check.Check, check.Samples)).PadLeft(6),
                perNode.PadLeft(9), "\n");
        }

        private static string ScreenLines(IReadOnlyList<long> screen, IReadOnlyList<long> withCause, Option<long> worst)
        {
            if (screen.Count == 0)
            {
                return "fail screen: no fail positions\n";
            }

            string worstText = worst.TryGet(out long microseconds) ? Decimal(microseconds, 1000) + " ms" : "not timed (no solve ran out)";
            return string.Concat(
                "fail screen on a phone ", Number(BenchVerdict.PhoneSlowdown), " times slower: p95 ", Percentile(screen, 950), " ms, p99 ",
                Percentile(screen, 990), " ms; with the fail cause too: p95 ", Percentile(withCause, 950), " ms, p99 ", Percentile(withCause, 990),
                " ms; with both solves run out: ", worstText, " (aim: ", Number(BenchVerdict.FailScreenAimMs), " ms)\n");
        }

        private static string GateLines(GateRun gate, long buildTicks, Option<GreyboxEstimate> greybox)
        {
            string greyboxText = greybox.TryGet(out GreyboxEstimate? estimate)
                ? string.Concat(
                    "; a covered level ", Decimal(estimate.CoveredTicksPerLevel / 10, 1000), " ms, a plain one ", Decimal(estimate.PlainTicksPerLevel / 10, 1000),
                    " ms, so the greybox pack's ", Number(GreyboxEstimate.CoveredLevels), " + ", Number(GreyboxEstimate.PlainLevels), " levels in about ",
                    Decimal(estimate.Ticks / 10, 1_000_000), " s")
                : "; the greybox pack's build time is not estimated";
            return string.Concat(
                "gate ", gate.Pack.Value, ": built ", Number(gate.Built), " of ", Number(gate.Slots), " slots (", Number(gate.Covered), " covered), ",
                Number((int)(buildTicks / TimeSpan.TicksPerMillisecond)), " ms", greyboxText, "\n",
                "loader rejects ", Number(gate.LoaderRejects), ", Multiple ", Number(gate.Multiple), ", other uniqueness answers ", Number(gate.OtherUniqueness),
                ", wrong answers ", Number(gate.WrongAnswers), ", par paths that do not win ", Number(gate.LosingParPaths),
                ", PeakPar mismatches ", Number(gate.PeakParMismatches), "; builder: ", BudgetText(gate.Budgets), "\n");
        }

        private static string BudgetText(BuildBudgets budgets) => string.Concat(
            Number(budgets.PeakParSolves), " PeakPar solves, ", Number(budgets.PeakParOverruns), " ran out; ", Number(budgets.Clues.Checks),
            " clue checks, ", Number(budgets.Clues.Overruns), " ran out; ", Number(budgets.GeneratorFaults), " generator faults");

        private static string Verdict(BenchJudgement judgement) => judgement switch
        {
            BenchJudgement.Passed => "passed",
            BenchJudgement.Failed failed => "failed: " + string.Join("; ", failed.Reasons.Select(reason => reason.Text)),
            BenchJudgement.NotJudged lacking => "not judged: " + string.Join("; ", lacking.Reasons.Select(reason => reason.Text)),
            _ => throw new ArgumentOutOfRangeException(nameof(judgement), "Unknown judgement."),
        };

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

        private static string Percentile(IReadOnlyList<long> microseconds, int perMille) =>
            Decimal(NodePercentiles.NearestRank(microseconds.OrderBy(time => time).ToList(), perMille), 1000);

        private static string Milliseconds(Stopwatch clock) => clock.ElapsedMilliseconds.ToString(CultureInfo.InvariantCulture);

        private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

        /// <summary>The value divided by the scale, with one decimal, rounded down: 12345 at 1000 is "12.3".</summary>
        private static string Decimal(long value, int scale) => string.Concat(
            (value / scale).ToString(CultureInfo.InvariantCulture), ".", (value % scale * 10 / scale).ToString(CultureInfo.InvariantCulture));
    }
}
