using System;
using PuzzleCore.Packs;
using PuzzleCore.Randomness;
using PuzzleCore.Search;

namespace PuzzleCore.Jam
{
    /// <summary>
    /// One campaign level ready to ship: the level, its PeakPar (fewest bays that win) with a par path that never
    /// uses more, and, on covered levels, the deduction grade. <see cref="LotGrades"/> grades it.
    /// </summary>
    public sealed record BuiltLevel(LotLevel Level, CapacityCount PeakPar, ReadOnlyArray<Exit> ParPath, Option<DeductionGrade.Graded> Deduction)
    {
        public int Slack => Level.Bays.Value - PeakPar.Value;
    }

    /// <summary>Why a campaign slot has no level. The pack builder must handle it (skip or regenerate), never hide it.</summary>
    public enum BuildFailure
    {
        PlainRejected,
        CoverRejected,
    }

    public abstract record BuildResult
    {
        private BuildResult()
        {
        }

        /// <summary>
        /// Why each plain generator try that did not build the level failed, in try order: all of them on PlainRejected, the
        /// tries before the one that built it otherwise. The bench (P9) counts the tries a budget lost.
        /// </summary>
        public ReadOnlyArray<TryFailure> FailedPlainTries { get; init; }

        /// <summary>The coverer's grade and uniqueness checks on a covered slot, with the ones that ran out; none on a plain slot.</summary>
        public ClueChecks ClueChecks { get; init; } = ClueChecks.None;

        public sealed record Built(BuiltLevel Level) : BuildResult;

        public sealed record Rejected(BuildFailure Reason) : BuildResult
        {
            /// <summary>
            /// For PlainRejected, the plain generator's reason for each of its tries, in try order; empty for
            /// CoverRejected. A pack's build report lists them.
            /// </summary>
            public ReadOnlyArray<TryFailure> GeneratorTries { get; init; }
        }
    }

    /// <summary>
    /// Builds campaign slot <c>index</c> of a pack from the content plan: the plain generator first,
    /// then the coverer when the plan covers that slot. A pack's slots come from <see cref="LotPackSequence"/>,
    /// which builds them in order with the novelty gate; the CLI, the playtest client and the pack writer use it,
    /// so they always agree. Building one slot alone (<see cref="Build(PackId, LevelIndex)"/>) is for tools that
    /// look at single slots: it differs from the pack's slot only where the gate refused a try.
    /// </summary>
    public static class LotPackBuilder
    {
        /// <summary>
        /// The version of the levels this builder makes, stamped into every pack (Q29). Version 1 is the generator as it
        /// stands since the pack writer (P7): the content plan, the plain generator with its novelty gate and the coverer
        /// on the one deduction ladder. Any change that alters generated content bumps it, and old versions are not kept
        /// runnable.
        /// </summary>
        public static GeneratorVersion GeneratorVersion => new GeneratorVersion(1);

        /// <summary>The slot on its own, with no novelty window.</summary>
        public static BuildResult Build(PackId pack, LevelIndex index) => Build(pack, index, NoveltyWindow.Empty);

        /// <summary>The slot, novel against the levels in <paramref name="recent"/> (TC8).</summary>
        public static BuildResult Build(PackId pack, LevelIndex index, NoveltyWindow recent) =>
            Build(pack, index, LotContentPlan.For(index), LotContentPlan.CoversFor(index), recent);

        /// <summary>
        /// The slot built from the given plan instead of the content plan's: the same plain generator and coverer. The
        /// bench (P9) builds its own pack this way.
        /// </summary>
        public static BuildResult Build(PackId pack, LevelIndex index, LotPlan plan, Option<CoverPlan> covers, NoveltyWindow recent) =>
            LotGenerator.Generate(pack, index, plan, recent) switch
            {
                GenerateResult.Generated plain => WithCovers(plain.Lot, pack, index, covers) with { FailedPlainTries = plain.Lot.FailedTries },
                GenerateResult.Rejected failed => new BuildResult.Rejected(BuildFailure.PlainRejected) { GeneratorTries = failed.Tries, FailedPlainTries = failed.Tries },
                _ => throw new InvalidOperationException("GenerateResult is a closed set."),
            };

        /// <summary>The plain level as built, or with its covers when the plan covers the slot.</summary>
        private static BuildResult WithCovers(GeneratedLot lot, PackId pack, LevelIndex index, Option<CoverPlan> covers)
        {
            if (!covers.TryGet(out CoverPlan? coverPlan))
            {
                return new BuildResult.Built(new BuiltLevel(lot.Level, lot.PeakPar, lot.ParPath, Option.None<DeductionGrade.Graded>()));
            }

            CoverResult cover = LotCoverer.Cover(lot.Level, pack, index, coverPlan);
            if (!(cover is CoverResult.Covered covered))
            {
                return new BuildResult.Rejected(BuildFailure.CoverRejected) { ClueChecks = cover.Checks };
            }

            return new BuildResult.Built(new BuiltLevel(covered.Lot.Level, lot.PeakPar, lot.ParPath, Option.Some(covered.Lot.Grade))) { ClueChecks = cover.Checks };
        }
    }
}
