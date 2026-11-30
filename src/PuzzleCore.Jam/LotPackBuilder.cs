using System;
using System.Collections.Generic;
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
        /// <summary>No try of the plain generator built a level.</summary>
        PlainRejected,

        /// <summary>The coverer could not cover the slot's plain level.</summary>
        CoverRejected,

        /// <summary>Tries built levels, and the slot's bot gates refused every one of them (P10); other tries may have failed before the gates.</summary>
        GatesRejected,
    }

    public abstract record BuildResult
    {
        private BuildResult()
        {
        }

        /// <summary>
        /// Why each plain generator try that did not build the level failed, in try order: all of them on PlainRejected and
        /// GatesRejected, the tries before the one that built it otherwise, the bot gates' refusals among them (P10). The
        /// bench (P9) counts the tries a budget lost.
        /// </summary>
        public ReadOnlyArray<TryFailure> FailedPlainTries { get; init; }

        /// <summary>
        /// The coverer's grade and uniqueness checks on a covered slot, with the ones that ran out, over every level it
        /// covered for the slot; none on a plain slot.
        /// </summary>
        public ClueChecks ClueChecks { get; init; } = ClueChecks.None;

        public sealed record Built(BuiltLevel Level) : BuildResult
        {
            /// <summary>
            /// On a covered slot, the plain level the coverer covered, as the plain generator built it: the same board,
            /// vehicles, bays, PeakPar and par path, without covers, tags or a deduction grade. The greybox test plays it as
            /// the covered level's plain twin (P12, Q88). None on a plain slot, whose level is plain already.
            /// </summary>
            public Option<BuiltLevel> Plain { get; init; }
        }

        public sealed record Rejected(BuildFailure Reason) : BuildResult
        {
            /// <summary>
            /// For PlainRejected and GatesRejected, the reason each try failed, in try order, the bot gates' refusals among
            /// them; empty for CoverRejected. A pack's build report lists them.
            /// </summary>
            public ReadOnlyArray<TryFailure> GeneratorTries { get; init; }
        }
    }

    /// <summary>
    /// Builds campaign slot <c>index</c> of a pack from its slot plan: the plain generator first, then the coverer when the
    /// plan covers that slot, then the slot's bot gates (P10). A pack's slots come from <see cref="LotPackSequence"/>, which
    /// builds them in order with the novelty gate; the CLI and the pack writer use it, so they always agree, and the
    /// playtest client loads the pack the writer wrote. Building one slot alone is for tools that look at single slots
    /// (with no novelty window; a slot with bot gates needs the bots,
    /// <see cref="Build(PackId, LevelIndex, LotContentPlan, NoveltyWindow, ILotGateBots)"/>): it differs from the pack's
    /// slot only where the novelty gate refused a try.
    /// </summary>
    public static class LotPackBuilder
    {
        /// <summary>The slot on its own, with no novelty window, for a slot without bot gates (a gated one throws: it needs the bots).</summary>
        public static BuildResult Build(PackId pack, LevelIndex index, LotContentPlan plan) =>
            Build(pack, index, plan, NoveltyWindow.Empty, NoGateBots.Instance);

        /// <summary>
        /// The slot of the content plan, novel against the levels in <paramref name="recent"/> (TC8), with its bot gates
        /// played by <paramref name="bots"/>. A slot past the plan's end has no plan: ArgumentOutOfRangeException.
        /// </summary>
        public static BuildResult Build(PackId pack, LevelIndex index, LotContentPlan plan, NoveltyWindow recent, ILotGateBots bots) =>
            Build(pack, index, plan.For(index), plan.TriesPerSlot, recent, bots);

        /// <summary>
        /// The slot built from the given plan instead of a content plan's, with the generator's usual tries and no bot gates.
        /// The bench (P9) builds its own pack this way.
        /// </summary>
        public static BuildResult Build(PackId pack, LevelIndex index, LotPlan plan, Option<CoverPlan> covers, NoveltyWindow recent) =>
            Build(pack, index, new LotSlotPlan(plan, covers, LotGates.None), LotGenerator.TriesPerSlot, recent, NoGateBots.Instance);

        /// <summary>
        /// The slot built from its slot plan, with <paramref name="tries"/> tries (at least one). The plain generator's tries
        /// run in order; each level a try builds is covered when the slot is covered, then judged by the slot's bot gates,
        /// and the first that passes is the slot's level. A level the gates refuse counts as a failed try, and the next try
        /// runs. A cover rejection ends the slot, as the coverer has had its own tries; its <c>GeneratorTries</c> stay empty,
        /// as on every cover rejection, even after gate refusals. So with no gates the slot's level is the first plain level
        /// the generator builds, covered: the build before P10.
        /// </summary>
        public static BuildResult Build(PackId pack, LevelIndex index, LotSlotPlan slot, int tries, NoveltyWindow recent, ILotGateBots bots)
        {
            if (tries < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(tries), tries, "A slot gets at least one try.");
            }

            var failures = new List<TryFailure>();
            ClueChecks checks = ClueChecks.None;
            bool gatesRefused = false;
            foreach (LotTry attempt in LotGenerator.Tries(pack, index, slot.Plain, recent, tries))
            {
                switch (attempt)
                {
                    case LotTry.Failed failed:
                        failures.Add(failed.Reason);
                        break;
                    case LotTry.Built plain:
                        BuildResult result = WithCovers(plain.Lot, pack, index, slot.Covers);
                        checks = checks.Plus(result.ClueChecks);
                        Option<TryFailure> refusal = result is BuildResult.Built built
                            ? slot.Gates.FirstFailure(bots, pack, index, built.Level)
                            : Option.None<TryFailure>();
                        if (!refusal.TryGet(out TryFailure gate))
                        {
                            return result with { FailedPlainTries = ReadOnlyArray.CopyOf(failures), ClueChecks = checks };
                        }

                        failures.Add(gate);
                        gatesRefused = true;
                        break;
                    default:
                        throw new InvalidOperationException("LotTry is a closed set.");
                }
            }

            BuildFailure reason = gatesRefused ? BuildFailure.GatesRejected : BuildFailure.PlainRejected;
            ReadOnlyArray<TryFailure> everyTry = ReadOnlyArray.CopyOf(failures);
            return new BuildResult.Rejected(reason) { GeneratorTries = everyTry, FailedPlainTries = everyTry, ClueChecks = checks };
        }

        /// <summary>The plain level as built, or with its covers when the plan covers the slot.</summary>
        private static BuildResult WithCovers(GeneratedLot lot, PackId pack, LevelIndex index, Option<CoverPlan> covers)
        {
            var plain = new BuiltLevel(lot.Level, lot.PeakPar, lot.ParPath, Option.None<DeductionGrade.Graded>());
            if (!covers.TryGet(out CoverPlan? coverPlan))
            {
                return new BuildResult.Built(plain);
            }

            CoverResult cover = LotCoverer.Cover(lot.Level, pack, index, coverPlan);
            if (!(cover is CoverResult.Covered covered))
            {
                return new BuildResult.Rejected(BuildFailure.CoverRejected) { ClueChecks = cover.Checks };
            }

            return new BuildResult.Built(new BuiltLevel(covered.Lot.Level, lot.PeakPar, lot.ParPath, Option.Some(covered.Lot.Grade)))
            {
                ClueChecks = cover.Checks,
                Plain = Option.Some(plain),
            };
        }
    }
}
