using System.Collections.Generic;
using System.Linq;
using PuzzleCore.Jam;
using PuzzleCore.Play;
using PuzzleCore.Randomness;
using PuzzleCore.Records;
using PuzzleCore.Rules;
using PuzzleCore.Search;

namespace PuzzleCore.Gen
{
    /// <summary>
    /// What the engineering gate's 1,000-level run found in a pack's first slots (P9): levels that do not load back from
    /// their own text, covered levels whose clues fix more than one answer (Multiple) or none (a contradiction or an
    /// overrun), par paths that do not win, and levels whose PeakPar differs from an independent min-peak search (the
    /// brief's PeakPar property).
    /// </summary>
    public sealed record GateRun(
        PackId Pack,
        int Slots,
        int Built,
        int Covered,
        int LoaderRejects,
        int Multiple,
        int OtherUniqueness,
        int LosingParPaths,
        int PeakParMismatches)
    {
        public bool Passed => LoaderRejects == 0 && Multiple == 0 && OtherUniqueness == 0 && LosingParPaths == 0 && PeakParMismatches == 0;
    }

    /// <summary>The engineering gate's run over a pack's first slots, as the pack holds them (P9, TC16).</summary>
    public static class LotGateRun
    {
        /// <summary>
        /// The pack's first slots under the plan, built in order with the novelty gate and the plan's bot gates
        /// (<see cref="LotPackSequence"/>, <see cref="LotGateBots"/>).
        /// </summary>
        public static ReadOnlyArray<PackSlot> Build(PackId pack, LotContentPlan plan, int count) =>
            LotPackSequence.First(pack, plan, count, NoveltyWindow.Empty, LotGateBots.Instance);

        /// <summary>
        /// Checks every built level: its text loads back to the same text, a covered level's clues fix exactly one answer,
        /// its par path replays to a win through the shared replay (as the validator plays a record), and its PeakPar equals
        /// the independent min-peak search and the peak of its own par path.
        /// </summary>
        public static GateRun Check(PackId pack, ReadOnlyArray<PackSlot> slots)
        {
            int built = 0;
            int covered = 0;
            int loaderRejects = 0;
            int multiple = 0;
            int otherUniqueness = 0;
            int losingParPaths = 0;
            int mismatches = 0;
            foreach (PackSlot slot in slots)
            {
                if (!(slot.Result is BuildResult.Built level))
                {
                    continue;
                }

                built++;
                LotLevel lot = level.Level.Level;
                if (!LoadsBack(lot))
                {
                    loaderRejects++;
                }

                if (lot.CoveredAtStartMask != 0)
                {
                    covered++;
                    switch (UniquenessCheck.Run(new LotClues(lot), LotBench.MeasureBudget))
                    {
                        case Uniqueness.Unique:
                            break;
                        case Uniqueness.Multiple:
                            multiple++;
                            break;
                        default:
                            otherUniqueness++;
                            break;
                    }
                }

                if (!ParPathWins(level.Level))
                {
                    losingParPaths++;
                }

                if (!PeakParHolds(level.Level))
                {
                    mismatches++;
                }
            }

            return new GateRun(pack, slots.Count, built, covered, loaderRejects, multiple, otherUniqueness, losingParPaths, mismatches);
        }

        private static bool LoadsBack(LotLevel level)
        {
            string text = LotText.Write(level);
            return LotText.Read(text) is LotTextResult.Read read
                && LotLoader.Load(read.Definition) is LoadResult.Loaded loaded
                && LotText.Write(loaded.Level) == text;
        }

        private static bool ParPathWins(BuiltLevel built)
        {
            var rules = new JamRules(built.Level);
            ReadOnlyArray<RecordAction<Exit>> actions = ReadOnlyArray.CopyOf(
                built.ParPath.Select(exit => (RecordAction<Exit>)new RecordAction<Exit>.Move(exit, new ElapsedMs(0))));
            ReplayReport report = Replay.Run(rules, rules.Start, PlayMode.Campaign, actions);
            return report.Verdict is ReplayVerdict.Valid valid && valid.Outcome is Outcome.Won;
        }

        private static bool PeakParHolds(BuiltLevel built) =>
            MinPeak.Of(built.Level) == built.PeakPar.Value && LotSolver.PeakOf(built.Level, built.ParPath) == built.PeakPar.Value;

        /// <summary>
        /// The independent check of PeakPar: an exhaustive memoised search for the lowest peak over every exit order. It knows
        /// nothing of bay limits and shares only the level's geometry with the solver.
        /// </summary>
        private static class MinPeak
        {
            public static int Of(LotLevel level) => From(level, 0U, new Dictionary<uint, int>());

            private static int From(LotLevel level, uint exited, Dictionary<uint, int> memo)
            {
                if (exited == level.AllExitedMask)
                {
                    return 0;
                }

                if (memo.TryGetValue(exited, out int known))
                {
                    return known;
                }

                var counts = new int[ColourId.MaxValue + 1];
                for (int piece = 0; piece < level.VehicleCount; piece++)
                {
                    if ((exited & (1U << piece)) != 0)
                    {
                        counts[level.Vehicles[piece].Colour.Value]++;
                    }
                }

                int occupied = counts.Sum(count => count % LotSolver.SetSize);
                int best = int.MaxValue;
                for (int piece = 0; piece < level.VehicleCount; piece++)
                {
                    bool isFree = (exited & (1U << piece)) == 0 && !level.FirstBlocker(new PieceId((byte)piece), exited).HasValue;
                    if (isFree)
                    {
                        best = System.Math.Min(best, System.Math.Max(occupied + 1, From(level, exited | (1U << piece), memo)));
                    }
                }

                memo[exited] = best;
                return best;
            }
        }
    }
}
