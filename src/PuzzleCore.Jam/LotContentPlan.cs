using System;
using PuzzleCore.Packs;

namespace PuzzleCore.Jam
{
    /// <summary>One slot's plan: its plain level's, its covers when the slot is covered, and its bot gates (P10).</summary>
    public sealed record LotSlotPlan(LotPlan Plain, Option<CoverPlan> Covers, LotGates Gates);

    /// <summary>
    /// A run of consecutive slots whose plans repeat a cycle: the run's n-th slot (from 0) takes the cycle's plan n mod its
    /// length. <see cref="Slots"/> is how many slots the run spans, or None for a plan's last run when the plan has no end.
    /// </summary>
    public sealed class LotSegment
    {
        public LotSegment(Option<int> slots, ReadOnlyArray<LotSlotPlan> cycle)
        {
            if (slots.TryGet(out int count) && count < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(slots), count, "A segment spans at least one slot.");
            }

            if (cycle.IsEmpty)
            {
                throw new ArgumentException("A segment's cycle holds at least one plan.", nameof(cycle));
            }

            Slots = slots;
            Cycle = cycle;
        }

        public Option<int> Slots { get; }

        public ReadOnlyArray<LotSlotPlan> Cycle { get; }
    }

    /// <summary>
    /// The content plan as data (P10, TC17): every slot's plan, read from a pc-lot-plan file (<see cref="LotPlanJson"/>), so
    /// a tuning change edits the file and builds a new pack with no code change. Its segments follow one another from slot
    /// 0. When the last one has no slot count the plan runs on without end; otherwise it ends after the last segment, and
    /// that is the campaign's length. The plan's generator version is stamped into every pack built from it (Q29): any
    /// change that alters what the plan builds, to the file or to the generator's code, gives the plan a new version.
    /// </summary>
    public sealed class LotContentPlan
    {
        /// <summary>The first slot of each segment.</summary>
        private readonly ReadOnlyArray<int> _starts;

        public LotContentPlan(GeneratorVersion generatorVersion, int triesPerSlot, ReadOnlyArray<LotSegment> segments)
        {
            if (triesPerSlot < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(triesPerSlot), triesPerSlot, "A slot gets at least one try.");
            }

            if (segments.IsEmpty)
            {
                throw new ArgumentException("A plan has at least one segment.", nameof(segments));
            }

            var starts = new int[segments.Count];
            int next = 0;
            for (int index = 0; index < segments.Count; index++)
            {
                starts[index] = next;
                bool isLast = index == segments.Count - 1;
                if (segments[index].Slots.TryGet(out int slots))
                {
                    next += slots;
                }
                else if (!isLast)
                {
                    throw new ArgumentException("Only the last segment may run on without end.", nameof(segments));
                }
            }

            GeneratorVersion = generatorVersion;
            TriesPerSlot = triesPerSlot;
            Segments = segments;
            _starts = ReadOnlyArray.Of(starts);
            Length = segments[segments.Count - 1].Slots.HasValue ? Option.Some(next) : Option.None<int>();
        }

        public GeneratorVersion GeneratorVersion { get; }

        /// <summary>How many tries of the plain generator a slot gets; the bot gates' rejections count among them.</summary>
        public int TriesPerSlot { get; }

        public ReadOnlyArray<LotSegment> Segments { get; }

        /// <summary>How many slots the plan has, or None when it runs on without end.</summary>
        public Option<int> Length { get; }

        public bool Holds(LevelIndex slot) => !Length.TryGet(out int length) || slot.Value < length;

        /// <summary>The slot's plan. A slot past the plan's end has none: ArgumentOutOfRangeException.</summary>
        public LotSlotPlan For(LevelIndex slot)
        {
            if (!Holds(slot))
            {
                throw new ArgumentOutOfRangeException(nameof(slot), slot.Value, "The plan ends before this slot.");
            }

            int segment = Segments.Count - 1;
            while (_starts[segment] > slot.Value)
            {
                segment--;
            }

            ReadOnlyArray<LotSlotPlan> cycle = Segments[segment].Cycle;
            return cycle[(slot.Value - _starts[segment]) % cycle.Count];
        }
    }
}
