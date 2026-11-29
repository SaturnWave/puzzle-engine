using System;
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
    /// their own text, covered levels whose clues fix more than one answer (Multiple), none (a contradiction or an overrun)
    /// or a wrong one, par paths that do not win, levels whose PeakPar differs from an independent min-peak search or from
    /// their par path's peak (the brief's PeakPar property), and what the budgets cost the builder.
    /// </summary>
    public sealed record GateRun(
        PackId Pack,
        int Slots,
        int Built,
        int Covered,
        int LoaderRejects,
        int Multiple,
        int OtherUniqueness,
        int WrongAnswers,
        int LosingParPaths,
        int PeakParMismatches,
        BuildBudgets Budgets)
    {
        public bool Passed =>
            LoaderRejects == 0 && Multiple == 0 && OtherUniqueness == 0 && WrongAnswers == 0 && LosingParPaths == 0
            && PeakParMismatches == 0 && Budgets.GeneratorFaults == 0;
    }

    /// <summary>The engineering gate's run over a pack's first levels, as the pack holds them (P9, TC16).</summary>
    public static class LotGateRun
    {
        /// <summary>
        /// The most slots a run reads for each level it asks for. A pack that builds fewer levels than half its slots stops
        /// there, and the bench's verdict says the run lacks levels.
        /// </summary>
        public const int MaxSlotsPerLevel = 2;

        /// <summary>
        /// The pack's slots under the plan in order from slot 0, each built as it is read, with the novelty gate and the
        /// plan's bot gates (<see cref="LotPackSequence"/>, <see cref="LotGateBots"/>; P10), up to the plan's last slot.
        /// </summary>
        public static IEnumerable<PackSlot> Slots(PackId pack, LotContentPlan plan)
        {
            var sequence = new LotPackSequence(pack, plan, NoveltyWindow.Empty, LotGateBots.Instance);
            for (int slot = 0; plan.Holds(new LevelIndex(slot)); slot++)
            {
                yield return sequence.BuildNext();
            }
        }

        /// <summary>
        /// The slots in order up to the one that builds the <paramref name="levels"/>th level, rejected ones included, reading
        /// no slot after it: the gate's 1,000-level pack. It stops early after <see cref="MaxSlotsPerLevel"/> slots a level.
        /// </summary>
        public static ReadOnlyArray<PackSlot> UntilBuilt(IEnumerable<PackSlot> slots, int levels)
        {
            if (levels < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(levels), levels, "A level count is never negative.");
            }

            var taken = new List<PackSlot>();
            int built = 0;
            using IEnumerator<PackSlot> next = slots.GetEnumerator();
            long maxSlots = (long)MaxSlotsPerLevel * levels;
            while (built < levels && taken.Count < maxSlots && next.MoveNext())
            {
                taken.Add(next.Current);
                built += next.Current.Result is BuildResult.Built ? 1 : 0;
            }

            return ReadOnlyArray.CopyOf(taken);
        }

        /// <summary>The pack's slots under the plan up to its <paramref name="levels"/>th level (<see cref="UntilBuilt"/>), or to the plan's end.</summary>
        public static ReadOnlyArray<PackSlot> Build(PackId pack, LotContentPlan plan, int levels) => UntilBuilt(Slots(pack, plan), levels);

        /// <summary>
        /// Checks every built level: its text loads back to the same text, a covered level's clues fix exactly one answer and
        /// it is the true colours, its par path replays to a win through the shared replay (as the validator plays a record),
        /// and its PeakPar equals the independent min-peak search and the peak of its own par path.
        /// </summary>
        public static GateRun Check(PackId pack, ReadOnlyArray<PackSlot> slots)
        {
            int built = 0;
            int covered = 0;
            int loaderRejects = 0;
            int multiple = 0;
            int otherUniqueness = 0;
            int wrongAnswers = 0;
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
                if (!RoundTrips(LotText.Write(lot)))
                {
                    loaderRejects++;
                }

                if (lot.CoveredAtStartMask != 0)
                {
                    covered++;
                    switch (UniquenessCheck.Run(new LotClues(lot), LotBench.MeasureBudget))
                    {
                        case Uniqueness.Unique unique:
                            wrongAnswers += IsTheTruth(lot, unique.Answer) ? 0 : 1;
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

            return new GateRun(
                pack, slots.Count, built, covered, loaderRejects, multiple, otherUniqueness, wrongAnswers, losingParPaths, mismatches,
                BuildBudgets.Of(slots.Select(slot => slot.Result)));
        }

        /// <summary>Whether a level text reads, loads and writes back to the same text: the gate's "zero loader rejects".</summary>
        public static bool RoundTrips(string text) =>
            LotText.Read(text) is LotTextResult.Read read
            && LotLoader.Load(read.Definition) is LoadResult.Loaded loaded
            && LotText.Write(loaded.Level) == text;

        /// <summary>Whether the clues' one answer gives every covered vehicle its true colour (the certificate, Q6).</summary>
        private static bool IsTheTruth(LotLevel level, HiddenAssignment answer) =>
            answer.Cells.All(cell => answer.ColourOf(cell).TryGet(out ColourId colour) && level.Vehicles[cell.Value].Colour == colour);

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
        /// nothing of bay limits and shares only the level's geometry with the solver. Its memo is one byte per exited mask,
        /// 2^vehicles of them: 16 MiB at the 24-vehicle cap, freed with the search.
        /// </summary>
        private sealed class MinPeak
        {
            private readonly LotLevel _level;
            private readonly byte[] _memo;
            private readonly int[] _counts = new int[ColourId.MaxValue + 1];

            private MinPeak(LotLevel level)
            {
                _level = level;
                _memo = new byte[1 << level.VehicleCount];
            }

            public static int Of(LotLevel level) => new MinPeak(level).From(0U);

            // The memo holds the peak plus one, so 0 means not computed yet. No state is a dead end: a built level can be
            // cleared, and a vehicle that leaves never blocks another, so some vehicle can always leave and best is always set
            // (left at int.MaxValue, best + 1 would overflow and throw under checked arithmetic).
            private int From(uint exited)
            {
                if (exited == _level.AllExitedMask)
                {
                    return 0;
                }

                if (_memo[exited] != 0)
                {
                    return _memo[exited] - 1;
                }

                int occupied = OccupiedAfter(exited);
                int best = int.MaxValue;
                for (int piece = 0; piece < _level.VehicleCount; piece++)
                {
                    bool isFree = (exited & (1U << piece)) == 0 && !_level.FirstBlocker(new PieceId((byte)piece), exited).HasValue;
                    if (isFree)
                    {
                        best = Math.Min(best, Math.Max(occupied + 1, From(exited | (1U << piece))));
                    }
                }

                _memo[exited] = (byte)(best + 1);
                return best;
            }

            /// <summary>The bays in use once the vehicles in the mask have left: each colour's count not yet in a full set.</summary>
            private int OccupiedAfter(uint exited)
            {
                Array.Clear(_counts, 0, _counts.Length);
                for (int piece = 0; piece < _level.VehicleCount; piece++)
                {
                    if ((exited & (1U << piece)) != 0)
                    {
                        _counts[_level.Vehicles[piece].Colour.Value]++;
                    }
                }

                return _counts.Sum(count => count % LotSolver.SetSize);
            }
        }
    }
}
