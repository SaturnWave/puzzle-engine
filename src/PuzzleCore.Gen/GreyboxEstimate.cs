using System.Collections.Generic;
using PuzzleCore.Jam;

namespace PuzzleCore.Gen
{
    /// <summary>A slot of the gate run and the time its build took, in ticks of 100 ns.</summary>
    public sealed record TimedSlot(PackSlot Slot, long Ticks);

    /// <summary>
    /// The greybox pack's build time, estimated from the gate run (P9): the time the covered slots took per covered level they
    /// built, and the plain slots' per plain level, for the greybox pack's 40 covered and 40 plain levels (Q31). A rejected
    /// slot's time counts against its kind, and a slot's kind is its plan's: covered when the content plan the gate run
    /// built gives it covers. The greybox build P12 made (<see cref="LotGreybox"/>) does more than this counts: the warm-up,
    /// three covered candidates a couple, sim's runs on each candidate's plain twin and both forms' grading, about 6 s in a
    /// Release build.
    /// </summary>
    public sealed record GreyboxEstimate(long CoveredTicksPerLevel, long PlainTicksPerLevel)
    {
        public const int CoveredLevels = 40;

        public const int PlainLevels = 40;

        /// <summary>The greybox pack's whole build time, in ticks of 100 ns.</summary>
        public long Ticks => (CoveredLevels * CoveredTicksPerLevel) + (PlainLevels * PlainTicksPerLevel);

        /// <summary>None unless the slots, built from <paramref name="plan"/>, built at least one covered and one plain level.</summary>
        public static Option<GreyboxEstimate> Of(IEnumerable<TimedSlot> slots, LotContentPlan plan)
        {
            var covered = new KindTotal();
            var plain = new KindTotal();
            foreach (TimedSlot timed in slots)
            {
                KindTotal kind = plan.For(timed.Slot.Slot).Covers.HasValue ? covered : plain;
                kind.Add(timed.Ticks, timed.Slot.Result is BuildResult.Built);
            }

            return covered.Levels == 0 || plain.Levels == 0
                ? Option.None<GreyboxEstimate>()
                : Option.Some(new GreyboxEstimate(covered.Ticks / covered.Levels, plain.Ticks / plain.Levels));
        }

        private sealed class KindTotal
        {
            public long Ticks { get; private set; }

            public int Levels { get; private set; }

            public void Add(long ticks, bool built)
            {
                Ticks += ticks;
                Levels += built ? 1 : 0;
            }
        }
    }
}
