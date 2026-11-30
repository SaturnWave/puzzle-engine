using System;
using System.Linq;
using PuzzleCore.Gen;
using PuzzleCore.Jam;
using PuzzleCore.Randomness;

namespace PuzzleCore.Tests.Support
{
    /// <summary>
    /// A covered level and its plain twin for greybox tests that need candidates but not a build: golden-gen's first covered
    /// slot under the golden plan, built once. The levels play no part in the pair rule or the reports' figures.
    /// </summary>
    internal static class GreyboxSamples
    {
        private static readonly Lazy<BuildResult.Built> CoveredSlot = new(() =>
        {
            int slot = Enumerable.Range(0, 100).First(index => Plans.Golden.For(new LevelIndex(index)).Covers.HasValue);
            return LotPackBuilder.Build(PackId.Parse("golden-gen").Or(default), new LevelIndex(slot), Plans.Golden) is BuildResult.Built built
                ? built
                : throw new InvalidOperationException("golden-gen's first covered slot no longer builds.");
        });

        public static BuiltLevel Covered => CoveredSlot.Value.Level;

        public static BuiltLevel Plain => CoveredSlot.Value.Plain.TryGet(out BuiltLevel? plain)
            ? plain
            : throw new InvalidOperationException("A covered slot's build keeps its plain level.");

        /// <summary>A candidate at the slot with these twin figures.</summary>
        public static GreyboxCandidate Candidate(int slot, int twinGreedy, int twinPlanner3) => new(
            slot: new LevelIndex(slot),
            covered: Covered,
            plain: Plain,
            twinGreedy: new PerMille(twinGreedy),
            twinPlanner3: new PerMille(twinPlanner3));
    }
}
