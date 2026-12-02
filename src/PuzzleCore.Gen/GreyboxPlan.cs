using System;
using System.Collections.Generic;
using System.Linq;
using PuzzleCore.Jam;

namespace PuzzleCore.Gen
{
    /// <summary>A run of consecutive slots: <see cref="Count"/> slots from <see cref="Start"/>, at least one.</summary>
    public sealed record SlotRun
    {
        public SlotRun(LevelIndex start, int count)
        {
            if (count < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(count), count, "A run holds at least one slot.");
            }

            Start = start;
            Count = count;
        }

        public LevelIndex Start { get; }

        public int Count { get; }

        public LevelIndex Last => new(checked(Start.Value + Count - 1));

        public IEnumerable<LevelIndex> Slots => Enumerable.Range(Start.Value, Count).Select(slot => new LevelIndex(slot));

        public bool Holds(LevelIndex slot) => slot.Value >= Start.Value && slot.Value <= Last.Value;
    }

    /// <summary>Why a content plan is not a greybox plan (<see cref="GreyboxPlan"/>). Closed set.</summary>
    public enum GreyboxPlanProblem
    {
        /// <summary>The plan runs on without end.</summary>
        Endless,

        /// <summary>No segment ends at the warm-up's last slot: a segment spans the warm-up's end, or the plan ends first.</summary>
        WarmUpSplit,

        /// <summary>No segment follows the warm-up.</summary>
        NoCouple,

        /// <summary>A segment after the warm-up holds more than one entry, or a plain one.</summary>
        CoupleNotOneCoveredEntry,

        /// <summary>A segment after the warm-up spans fewer slots than a couple's candidates (<see cref="GreyboxPlan.CandidatesPerCouple"/>).</summary>
        CoupleTooFewSlots,
    }

    /// <summary>A greybox plan, or the first problem that keeps a content plan from being one. Closed set.</summary>
    public abstract record GreyboxPlanResult
    {
        private GreyboxPlanResult()
        {
        }

        public sealed record Read(GreyboxPlan Plan) : GreyboxPlanResult;

        /// <summary>The problem, and the segment it is in (from 0); for <see cref="GreyboxPlanProblem.Endless"/>, the last.</summary>
        public sealed record NotGreybox(GreyboxPlanProblem Problem, int Segment) : GreyboxPlanResult;
    }

    /// <summary>
    /// A content plan in P10's format read as the greybox test's plan (P12, Q88). Its first segments span the warm-up, the
    /// first <see cref="WarmUpSlots"/> slots, which both forms play first. Each later segment is a couple: one covered entry
    /// over at least <see cref="CandidatesPerCouple"/> slots, whose slots build the couple's candidate boards. The plan file
    /// knows nothing of couples; this is the shape the greybox build asks of it.
    /// </summary>
    public sealed class GreyboxPlan
    {
        /// <summary>The warm-up's slot count: levels 1-11, P10's onboarding range (Q88).</summary>
        public const int WarmUpSlots = 11;

        /// <summary>
        /// How many candidates a couple chooses its pair from (Q88): every level its slots build, so a couple's segment has
        /// this many slots and one more for each slot the build leaves out. Which slots it leaves out depends on the build's
        /// pack id, as every random stream does, so a build under another pack id may need other slot counts; the greybox
        /// command names each couple that does not fit.
        /// </summary>
        public const int CandidatesPerCouple = 3;

        private GreyboxPlan(LotContentPlan content, ReadOnlyArray<SlotRun> couples)
        {
            Content = content;
            Couples = couples;
        }

        public LotContentPlan Content { get; }

        /// <summary>The warm-up's slots: the plan's first <see cref="WarmUpSlots"/>.</summary>
        public static SlotRun WarmUp { get; } = new(new LevelIndex(0), WarmUpSlots);

        /// <summary>Each couple's slots, in plan order; the couple's candidates are built in them.</summary>
        public ReadOnlyArray<SlotRun> Couples { get; }

        /// <summary>The plan's slot count: the warm-up's and every couple's.</summary>
        public int Length => Couples[Couples.Count - 1].Last.Value + 1;

        /// <summary>
        /// The level count of each form the plan's build makes (<see cref="GreyboxBuild.FormLength"/>): the warm-up's and
        /// two per couple. Known before the build, so a command can refuse a count past it before any bot plays.
        /// </summary>
        public int FormLength => GreyboxBuild.FormLengthOf(Couples.Count);

        public static GreyboxPlanResult Of(LotContentPlan plan)
        {
            if (!plan.Length.HasValue)
            {
                return new GreyboxPlanResult.NotGreybox(GreyboxPlanProblem.Endless, plan.Segments.Count - 1);
            }

            int segment = 0;
            int start = 0;
            while (start < WarmUpSlots && segment < plan.Segments.Count)
            {
                start += SlotsOf(plan.Segments[segment]);
                segment++;
            }

            if (start != WarmUpSlots)
            {
                return new GreyboxPlanResult.NotGreybox(GreyboxPlanProblem.WarmUpSplit, segment - 1);
            }

            if (segment == plan.Segments.Count)
            {
                return new GreyboxPlanResult.NotGreybox(GreyboxPlanProblem.NoCouple, segment - 1);
            }

            var couples = new List<SlotRun>();
            for (; segment < plan.Segments.Count; segment++)
            {
                LotSegment couple = plan.Segments[segment];
                bool isOneCoveredEntry = couple.Cycle.Count == 1 && couple.Cycle[0].Covers.HasValue;
                if (!isOneCoveredEntry)
                {
                    return new GreyboxPlanResult.NotGreybox(GreyboxPlanProblem.CoupleNotOneCoveredEntry, segment);
                }

                if (SlotsOf(couple) < CandidatesPerCouple)
                {
                    return new GreyboxPlanResult.NotGreybox(GreyboxPlanProblem.CoupleTooFewSlots, segment);
                }

                couples.Add(new SlotRun(new LevelIndex(start), SlotsOf(couple)));
                start += SlotsOf(couple);
            }

            return new GreyboxPlanResult.Read(new GreyboxPlan(plan, ReadOnlyArray.CopyOf(couples)));
        }

        /// <summary>A segment's slot count; every segment of a plan with an end has one.</summary>
        private static int SlotsOf(LotSegment segment) => segment.Slots.TryGet(out int slots)
            ? slots
            : throw new InvalidOperationException("Only an endless plan's last segment has no slot count.");
    }
}
