using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace PuzzleCore.Gen
{
    /// <summary>A check's samples with this machine's time per node in picoseconds, when the check visited any node.</summary>
    public sealed record TimedSamples(BenchCheck Check, ReadOnlyArray<BenchSample> Samples, Option<long> PicosecondsPerNode)
    {
        /// <summary>The time per node of samples that took <paramref name="elapsedTicks"/> (100 ns each) to measure.</summary>
        public static TimedSamples Of(BenchCheck check, ReadOnlyArray<BenchSample> samples, long elapsedTicks)
        {
            long nodes = samples.Sum(sample => (long)sample.Nodes.Value);
            return new TimedSamples(check, samples, nodes == 0 ? Option.None<long>() : Option.Some(elapsedTicks * 100_000 / nodes));
        }
    }

    /// <summary>
    /// Everything the engineering gate is judged on: the bench pack's build, every check's samples, the fail positions, the
    /// fail screen's answer time on the phone for each of them, the time of a fail screen whose two solves both run out
    /// (none when no solve ran out of the budget), the positions that would need the rewind fallback, the 1,000-level run,
    /// and the greybox pack's build time estimated from that run (none when it built no covered or no plain level).
    /// </summary>
    public sealed record BenchEvidence(
        BenchBuild Build,
        ReadOnlyArray<TimedSamples> Checks,
        int FailPositions,
        ReadOnlyArray<long> ScreenMicroseconds,
        Option<long> WorstScreenMicroseconds,
        int RewindFallbackCases,
        GateRun Gate,
        Option<GreyboxEstimate> Greybox);

    /// <summary>What the engineering gate judges (P9). Every reason a judgement gives is about one of these. Closed set.</summary>
    public enum GateCriterion
    {
        /// <summary>Every shape of the bench plan has a built level.</summary>
        BenchShapes,

        /// <summary>Every check of the bench has samples.</summary>
        CheckPresent,

        /// <summary>Each check has at least <see cref="BenchVerdict.MinimumSamples"/> samples.</summary>
        CheckSamples,

        /// <summary>Each check's p99 single solve is within its default budget, and none of its solves ran out.</summary>
        CheckBudget,

        /// <summary>At most 1% of the generator's PeakPar solves at the caps ran out.</summary>
        PeakParOverruns,

        /// <summary>At most 1% of the coverer's checks at the caps ran out.</summary>
        ClueOverruns,

        /// <summary>The generator never faulted at the caps.</summary>
        GeneratorFaults,

        /// <summary>At least <see cref="BenchVerdict.MinimumFailPositions"/> fail positions.</summary>
        FailPositions,

        /// <summary>Every fail position's fail screen is timed.</summary>
        ScreenTimes,

        /// <summary>The fail screen's p95 on the phone is within the aim.</summary>
        ScreenP95,

        /// <summary>A fail screen whose two solves both run out is timed.</summary>
        WorstScreenTimed,

        /// <summary>That fail screen is within the aim on the phone.</summary>
        WorstScreen,

        /// <summary>No fail position needs the rewind fallback.</summary>
        RewindFallback,

        /// <summary>The gate run built at least <see cref="BenchVerdict.GateLevels"/> levels.</summary>
        GateLevels,

        /// <summary>The gate run built at least <see cref="BenchVerdict.MinimumSamples"/> covered levels.</summary>
        GateCovered,

        /// <summary>The gate run found no fault.</summary>
        GateFaults,

        /// <summary>The greybox pack's build time is estimated.</summary>
        GreyboxEstimated,

        /// <summary>The greybox pack builds within the aim.</summary>
        GreyboxBuild,
    }

    /// <summary>A reason a judgement gives: the criterion it is about, and the line the bench prints for it.</summary>
    public sealed record GateReason(GateCriterion Criterion, string Text);

    /// <summary>The engineering gate's verdict. Closed set.</summary>
    public abstract record BenchJudgement
    {
        private BenchJudgement()
        {
        }

        public sealed record Passed : BenchJudgement;

        /// <summary>A criterion failed; the reasons name each failed one, then any that the run was too small to judge.</summary>
        public sealed record Failed(ReadOnlyArray<GateReason> Reasons) : BenchJudgement;

        /// <summary>Nothing failed, but the run was too small to judge the gate: the reasons say what it lacked.</summary>
        public sealed record NotJudged(ReadOnlyArray<GateReason> Reasons) : BenchJudgement;
    }

    /// <summary>
    /// The bench's judgement of the engineering gate (P9). It needs the evidence the gate names: every shape of the bench
    /// plan built, at least <see cref="MinimumSamples"/> samples of every check, <see cref="MinimumFailPositions"/> fail
    /// positions with each fail screen timed, an overrun to time, and a run of <see cref="GateLevels"/> campaign levels with
    /// at least <see cref="MinimumSamples"/> of them covered and both kinds timed. It then passes when every check's p99
    /// single solve is within its default budget with nothing run out; at most 1% of the builder's budgeted solves and checks
    /// ran out at the caps, with no generator fault; the fail screen's p95 and its worst case on a phone
    /// <see cref="PhoneSlowdown"/> times slower are within <see cref="FailScreenAimMs"/>; no position needs the rewind
    /// fallback; the 1,000-level run found nothing; and the greybox pack builds within <see cref="GreyboxBuildAimSeconds"/>.
    /// </summary>
    public static class BenchVerdict
    {
        /// <summary>How much slower the mid-range reference phone (Q45) is assumed to be than the PC; P13 measures it.</summary>
        public const int PhoneSlowdown = 10;

        /// <summary>Q45's aim: the fail screen answers within 250 ms for 95% of fails.</summary>
        public const int FailScreenAimMs = 250;

        /// <summary>The fewest samples a check's p99 is judged on, and the fewest covered levels the gate run must build.</summary>
        public const int MinimumSamples = 100;

        /// <summary>The fewest fail positions: P13's timing log replays at least 200 fail screens.</summary>
        public const int MinimumFailPositions = 200;

        /// <summary>The engineering gate's run: a 1,000-level generated pack, counted in built levels.</summary>
        public const int GateLevels = 1000;

        /// <summary>
        /// The bench's own reading of the brief's third check, that the generation rate "can sustain the greybox pack": the
        /// pack's 40 covered and 40 plain levels rebuild offline within a minute on this PC.
        /// </summary>
        public const int GreyboxBuildAimSeconds = 60;

        /// <summary>The samples that ran out or whose largest solve is over the check's default budget.</summary>
        public static int OverBudget(BenchCheck check, IEnumerable<BenchSample> samples)
        {
            int budget = LotBench.DefaultBudgetFor(check).Nodes;
            return samples.Count(sample => sample.RanOut || sample.LargestSolve.Value > budget);
        }

        /// <summary>Nothing ran out, and the p99 of the largest single solve is within the default budget (true for no samples).</summary>
        public static bool BudgetHolds(BenchCheck check, IReadOnlyCollection<BenchSample> samples) =>
            !samples.Any(sample => sample.RanOut)
            && (!NodePercentiles.Of(samples.Select(sample => sample.LargestSolve)).TryGet(out NodePercentiles? largest)
                || largest.P99.Value <= LotBench.DefaultBudgetFor(check).Nodes);

        /// <summary>Phone microseconds of a time measured in ticks of 100 ns on the PC.</summary>
        public static long PhoneMicroseconds(long ticks) => ticks * PhoneSlowdown / 10;

        /// <summary>The fail screen fits Q45 when its p95 on the phone is within the aim (true for no fail positions).</summary>
        public static bool ScreenFits(IReadOnlyList<long> phoneMicroseconds) =>
            phoneMicroseconds.Count == 0 || NodePercentiles.NearestRank(Sorted(phoneMicroseconds), 950) <= FailScreenAimMs * 1000L;

        /// <summary>At most 1% of <paramref name="runs"/> ran out: the p99 finished within the budget (true for none run).</summary>
        public static bool WithinP99(int overruns, int runs) => overruns * 100L <= runs;

        /// <summary>
        /// A fail screen whose near-miss and rewind-reach solves both run out: the slowest timed overrun of each budget added,
        /// in phone microseconds. Each overrun is a full-level solve that uses its whole budget. None unless both budgets have
        /// a timed overrun.
        /// </summary>
        public static Option<long> WorstScreenMicroseconds(IReadOnlyCollection<long> nearMissOverrunTicks, IReadOnlyCollection<long> rewindReachOverrunTicks) =>
            nearMissOverrunTicks.Count == 0 || rewindReachOverrunTicks.Count == 0
                ? Option.None<long>()
                : Option.Some(PhoneMicroseconds(nearMissOverrunTicks.Max() + rewindReachOverrunTicks.Max()));

        public static BenchJudgement Judge(BenchEvidence evidence)
        {
            var reasons = new Reasons();
            JudgeTheBuild(evidence.Build, reasons);
            JudgeTheChecks(evidence.Checks, reasons);
            JudgeTheScreen(evidence, reasons);
            JudgeTheRun(evidence.Gate, evidence.Greybox, reasons);
            return reasons.Judgement();
        }

        private static void JudgeTheBuild(BenchBuild build, Reasons reasons)
        {
            if (!build.MissingShapes.IsEmpty)
            {
                reasons.Lack(GateCriterion.BenchShapes, Number(build.MissingShapes.Count) + " of the bench plan's shapes have no built level");
            }

            if (!WithinP99(build.Budgets.PeakParOverruns, build.Budgets.PeakParSolves))
            {
                reasons.Fail(GateCriterion.PeakParOverruns, "over 1% of the generator's PeakPar solves at the caps ran out of the budget");
            }

            if (!WithinP99(build.Budgets.Clues.Overruns, build.Budgets.Clues.Checks))
            {
                reasons.Fail(GateCriterion.ClueOverruns, "over 1% of the coverer's checks at the caps ran out of the budget");
            }

            if (build.Budgets.GeneratorFaults > 0)
            {
                reasons.Fail(
                    GateCriterion.GeneratorFaults,
                    "the generator faulted at the caps: " + Number(build.Budgets.GeneratorFaults) + " tries its loader refused or its witness lost");
            }
        }

        private static void JudgeTheChecks(IReadOnlyCollection<TimedSamples> checks, Reasons reasons)
        {
            foreach (BenchCheck missing in LotBench.Checks.Where(check => !checks.Any(timed => timed.Check == check)))
            {
                reasons.Lack(GateCriterion.CheckPresent, "the bench has no samples of " + LotBench.NameOf(missing));
            }

            foreach (TimedSamples check in checks)
            {
                string name = LotBench.NameOf(check.Check);
                if (check.Samples.Count < MinimumSamples)
                {
                    reasons.Lack(GateCriterion.CheckSamples, name + " has " + Number(check.Samples.Count) + " samples, under " + Number(MinimumSamples));
                }

                if (!BudgetHolds(check.Check, check.Samples))
                {
                    reasons.Fail(GateCriterion.CheckBudget, name + "'s p99 single solve is over its budget, or a solve ran out");
                }
            }
        }

        private static void JudgeTheScreen(BenchEvidence evidence, Reasons reasons)
        {
            if (evidence.FailPositions < MinimumFailPositions)
            {
                reasons.Lack(GateCriterion.FailPositions, Number(evidence.FailPositions) + " fail positions, under " + Number(MinimumFailPositions));
            }

            if (evidence.ScreenMicroseconds.Count != evidence.FailPositions)
            {
                reasons.Lack(
                    GateCriterion.ScreenTimes,
                    Number(evidence.ScreenMicroseconds.Count) + " fail screens timed, for " + Number(evidence.FailPositions) + " fail positions");
            }

            if (!ScreenFits(evidence.ScreenMicroseconds))
            {
                reasons.Fail(GateCriterion.ScreenP95, "the fail screen's p95 on the phone is over " + Number(FailScreenAimMs) + " ms");
            }

            if (!evidence.WorstScreenMicroseconds.TryGet(out long worst))
            {
                reasons.Lack(GateCriterion.WorstScreenTimed, "no solve ran out of the fail-screen budgets, so their worst case is not timed");
            }
            else if (worst > FailScreenAimMs * 1000L)
            {
                reasons.Fail(GateCriterion.WorstScreen, "a fail screen whose two solves both run out takes over " + Number(FailScreenAimMs) + " ms on the phone");
            }

            if (evidence.RewindFallbackCases > 0)
            {
                reasons.Fail(GateCriterion.RewindFallback, "rewind reach needs the fallback at " + Number(evidence.RewindFallbackCases) + " of the fail positions");
            }
        }

        private static void JudgeTheRun(GateRun gate, Option<GreyboxEstimate> greybox, Reasons reasons)
        {
            if (gate.Built < GateLevels)
            {
                reasons.Lack(GateCriterion.GateLevels, "the gate run built " + Number(gate.Built) + " levels, under " + Number(GateLevels));
            }

            if (gate.Covered < MinimumSamples)
            {
                reasons.Lack(GateCriterion.GateCovered, "the gate run built " + Number(gate.Covered) + " covered levels, under " + Number(MinimumSamples));
            }

            if (!gate.Passed)
            {
                reasons.Fail(GateCriterion.GateFaults, "the gate run found faults in " + gate.Pack.Value);
            }

            if (!greybox.TryGet(out GreyboxEstimate? estimate))
            {
                reasons.Lack(GateCriterion.GreyboxEstimated, "the gate run built no covered or no plain level, so the greybox pack's build time is not estimated");
            }
            else if (estimate.Ticks > GreyboxBuildAimSeconds * TimeSpan.TicksPerSecond)
            {
                reasons.Fail(
                    GateCriterion.GreyboxBuild,
                    "the greybox pack's " + Number(GreyboxEstimate.CoveredLevels) + " covered and " + Number(GreyboxEstimate.PlainLevels)
                    + " plain levels would take over " + Number(GreyboxBuildAimSeconds) + " s to build");
            }
        }

        private static List<long> Sorted(IEnumerable<long> values) => values.OrderBy(value => value).ToList();

        private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

        /// <summary>The reasons a judgement collects: the failed ones are listed first, then the ones the run lacked.</summary>
        private sealed class Reasons
        {
            private readonly List<GateReason> _failed = new();
            private readonly List<GateReason> _lacking = new();

            public void Fail(GateCriterion criterion, string text) => _failed.Add(new GateReason(criterion, text));

            public void Lack(GateCriterion criterion, string text) => _lacking.Add(new GateReason(criterion, text));

            public BenchJudgement Judgement()
            {
                if (_failed.Count > 0)
                {
                    return new BenchJudgement.Failed(ReadOnlyArray.CopyOf(_failed.Concat(_lacking)));
                }

                return _lacking.Count > 0 ? new BenchJudgement.NotJudged(ReadOnlyArray.CopyOf(_lacking)) : new BenchJudgement.Passed();
            }
        }
    }
}
