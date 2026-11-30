using System;
using System.Collections.Generic;
using System.Linq;
using PuzzleCore.Jam;

namespace PuzzleCore.Gen
{
    /// <summary>
    /// One candidate board of a couple (Q88): the covered level the greybox build built in one of the couple's slots, its
    /// plain twin (the same level without covers or tags), and the plain twin's Won per mille for Greedy and Planner3 over
    /// sim's 200 runs, which choose the couple's pair. A covered level's own figures never choose it.
    /// </summary>
    public sealed record GreyboxCandidate(LevelIndex Slot, BuiltLevel Covered, BuiltLevel Plain, PerMille Greedy, PerMille Planner3);

    /// <summary>
    /// A couple of the greybox test (Q88): the candidates the build built in its slots, in slot order, the slots it left
    /// out, and the two candidates the couple keeps, the pair closest on their plain twins' figures (<see cref="First"/>
    /// before <see cref="Second"/> in slot order). Form A shows the first covered and the second plain, form B the reverse.
    /// </summary>
    public sealed class GreyboxCouple
    {
        public GreyboxCouple(IEnumerable<GreyboxCandidate> candidates, IEnumerable<RejectedSlot> rejected)
        {
            Candidates = ReadOnlyArray.CopyOf(candidates);
            Rejected = ReadOnlyArray.CopyOf(rejected);
            if (Candidates.Count < 2)
            {
                throw new ArgumentException("A couple keeps two of its candidates, so it has at least two.", nameof(candidates));
            }

            for (int index = 1; index < Candidates.Count; index++)
            {
                if (Candidates[index].Slot.Value <= Candidates[index - 1].Slot.Value)
                {
                    throw new ArgumentException("A couple's candidates are in strictly ascending slot order.", nameof(candidates));
                }
            }

            (First, Second) = ClosestPair(Candidates);
        }

        public ReadOnlyArray<GreyboxCandidate> Candidates { get; }

        /// <summary>The couple's slots that the build left out, in slot order.</summary>
        public ReadOnlyArray<RejectedSlot> Rejected { get; }

        public GreyboxCandidate First { get; }

        public GreyboxCandidate Second { get; }

        /// <summary>How far apart the kept pair's plain twins are on Greedy's Won per mille.</summary>
        public PerMille GreedyGap => GapOf(First.Greedy, Second.Greedy);

        /// <summary>How far apart the kept pair's plain twins are on Planner3's Won per mille.</summary>
        public PerMille Planner3Gap => GapOf(First.Planner3, Second.Planner3);

        /// <summary>
        /// The pair the couple keeps: the smallest larger gap of the two figures; on a tie, the smallest sum of both gaps,
        /// then the earliest first slot, then the earliest second slot.
        /// </summary>
        private static (GreyboxCandidate First, GreyboxCandidate Second) ClosestPair(ReadOnlyArray<GreyboxCandidate> candidates)
        {
            IEnumerable<(GreyboxCandidate First, GreyboxCandidate Second)> pairs =
                from first in Enumerable.Range(0, candidates.Count)
                from second in Enumerable.Range(first + 1, candidates.Count - first - 1)
                select (candidates[first], candidates[second]);

            // OrderBy is stable, so pairs that tie on both gaps keep their slot order.
            return pairs
                .OrderBy(pair => Math.Max(GapOf(pair.First.Greedy, pair.Second.Greedy).Value, GapOf(pair.First.Planner3, pair.Second.Planner3).Value))
                .ThenBy(pair => GapOf(pair.First.Greedy, pair.Second.Greedy).Value + GapOf(pair.First.Planner3, pair.Second.Planner3).Value)
                .First();
        }

        private static PerMille GapOf(PerMille one, PerMille other) => new(Math.Abs(one.Value - other.Value));
    }
}
