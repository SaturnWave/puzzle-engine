using System;
using System.Collections.Generic;
using System.Linq;
using PuzzleCore.Gen;
using PuzzleCore.Jam;
using PuzzleCore.Packs;
using PuzzleCore.Randomness;
using PuzzleCore.Search;
using PuzzleCore.Tests.Jam;
using PuzzleCore.Tests.Support;
using Xunit;

namespace PuzzleCore.Tests.Gen
{
    /// <summary>
    /// The engineering gate's run over a pack's first slots (P9): the campaign's first levels pass every check, and each
    /// kind of fault it looks for is counted once for every level that has it.
    /// </summary>
    public sealed class LotGateRunTests
    {
        private static readonly PackId Campaign = PackId.Parse("campaign-jam").Or(default);

        private static readonly NodeBudget Ample = new(1_000_000);

        [Fact]
        public void The_campaigns_first_slots_pass_every_check()
        {
            ReadOnlyArray<PackSlot> slots = LotGateRun.Build(Campaign, Plans.Golden, 30);

            GateRun run = LotGateRun.Check(Campaign, slots);

            // Slots 20 to 29 hold the first covered levels: 24 and 29 (every slot from 20 with index mod 5 = 4).
            Assert.Equal(
                new GateRun(Campaign, Slots: 30, Built: 30, Covered: 2, LoaderRejects: 0, Multiple: 0, OtherUniqueness: 0, WrongAnswers: 0,
                    LosingParPaths: 0, PeakParMismatches: 0, Budgets: run.Budgets),
                run);
            Assert.Equal((0, 0, 0), (run.Budgets.PeakParOverruns, run.Budgets.Clues.Overruns, run.Budgets.GeneratorFaults));
            Assert.True(run.Budgets.PeakParSolves >= 30, "Fewer PeakPar solves than built levels.");
            Assert.True(run.Passed);
        }

        [Fact]
        public void Each_kind_of_fault_is_counted_once_for_each_level_that_has_it()
        {
            BuiltLevel good = Assert.IsType<BuildResult.Built>(LotGateRun.Build(Campaign, Plans.Golden, 1)[0].Result).Level;
            ReadOnlyArray<Exit> peakOfFour = Exits(0, 1, 3, 6, 4, 7, 2, 5, 8);
            var slots = new List<PackSlot>
            {
                // Free cars: B R B B, R R, Y Y Y wins with a peak of 4, though 3 bays can win. The first claims a PeakPar of 4,
                // which only the min-peak search refutes; the second claims the right 3 with a path that peaks at 4.
                Slot(new BuiltLevel(FreeCars(), new CapacityCount(4), peakOfFour, Option.None<DeductionGrade.Graded>())),
                Slot(new BuiltLevel(FreeCars(), new CapacityCount(3), peakOfFour, Option.None<DeductionGrade.Graded>())),

                // A blue and a red car under covers, with no tag: two answers.
                Slot(Solved(FreeCars(new[] { 0, 1 }))),
                new PackSlot(new LevelIndex(0), new BuildResult.Rejected(BuildFailure.PlainRejected)),
            };

            // The one blue cover tagged "not blue": no answer.
            slots.AddRange(Enumerable.Repeat(Slot(Solved(FreeCars(new[] { 0 }, new LotClue.Not(new PieceId(0), Boards.Blue)))), 3));

            // The blue and the red cover, the blue one tagged "not blue": the one answer swaps them.
            slots.AddRange(Enumerable.Repeat(Slot(Solved(FreeCars(new[] { 0, 1 }, new LotClue.Not(new PieceId(0), Boards.Blue)))), 4));

            // A par path that plays its last exit twice: the replay refuses it, and its peak is still PeakPar.
            slots.AddRange(Enumerable.Repeat(Slot(good with { ParPath = ReadOnlyArray.CopyOf(good.ParPath.Append(good.ParPath[good.ParPath.Count - 1])) }), 5));

            GateRun run = LotGateRun.Check(Campaign, ReadOnlyArray.CopyOf(slots));

            Assert.Equal(4, LotSolver.PeakOf(FreeCars(), peakOfFour));
            Assert.Equal(
                new GateRun(Campaign, Slots: 16, Built: 15, Covered: 8, LoaderRejects: 0, Multiple: 1, OtherUniqueness: 3, WrongAnswers: 4,
                    LosingParPaths: 5, PeakParMismatches: 2, Budgets: new BuildBudgets(15, 0, ClueChecks.None, 0)),
                run);
            Assert.False(run.Passed);
        }

        [Fact]
        public void A_generator_fault_in_a_slots_tries_fails_the_run()
        {
            BuiltLevel good = Assert.IsType<BuildResult.Built>(LotGateRun.Build(Campaign, Plans.Golden, 1)[0].Result).Level;
            var faulted = new PackSlot(new LevelIndex(0), new BuildResult.Built(good) { FailedPlainTries = ReadOnlyArray.Of(TryFailure.LoaderRejected) });

            GateRun run = LotGateRun.Check(Campaign, ReadOnlyArray.Of(faulted));

            Assert.Equal(1, run.Budgets.GeneratorFaults);
            Assert.False(run.Passed);
        }

        [Fact]
        public void A_level_text_round_trips_only_when_it_reads_loads_and_writes_back_to_itself()
        {
            string text = LotText.Write(Assert.IsType<BuildResult.Built>(LotGateRun.Build(Campaign, Plans.Golden, 1)[0].Result).Level.Level);

            Assert.True(LotGateRun.RoundTrips(text));
            Assert.False(LotGateRun.RoundTrips("not a level text"));
            Assert.False(LotGateRun.RoundTrips(text + "\nextra=1"));
        }

        [Fact]
        public void The_gate_run_reads_the_slots_up_to_its_last_level_and_no_further()
        {
            // campaign-jam's slot 62 is its first reject, so its first 63 levels take slots 0 to 63.
            int read = 0;
            IEnumerable<PackSlot> Counted()
            {
                foreach (PackSlot slot in LotGateRun.Slots(Campaign, Plans.Golden))
                {
                    read++;
                    yield return slot;
                }
            }

            ReadOnlyArray<PackSlot> slots = LotGateRun.UntilBuilt(Counted(), 63);

            Assert.Equal(64, slots.Count);
            Assert.Equal(64, read);
            Assert.Equal(Enumerable.Range(0, 64), slots.Select(slot => slot.Slot.Value));
            Assert.Equal(63, slots.Count(slot => slot.Result is BuildResult.Built));
            Assert.IsType<BuildResult.Rejected>(slots[62].Result);
        }

        [Fact]
        public void A_run_over_a_plan_that_ends_first_stops_at_the_plans_last_slot()
        {
            // A three-slot plan of the golden plan's first board (P10): asked for ten levels, the run reads its three slots.
            var board = new LotSlotPlan(Plans.Golden.For(new LevelIndex(0)).Plain, Option.None<CoverPlan>(), LotGates.None);
            var plan = new LotContentPlan(new GeneratorVersion(9), 20, ReadOnlyArray.Of(new LotSegment(Option.Some(3), ReadOnlyArray.Of(board))));

            ReadOnlyArray<PackSlot> slots = LotGateRun.Build(Campaign, plan, 10);

            Assert.Equal(new[] { 0, 1, 2 }, slots.Select(slot => slot.Slot.Value));
        }

        [Fact]
        public void A_run_that_builds_too_few_levels_stops_after_two_slots_a_level()
        {
            var rejected = new PackSlot(new LevelIndex(0), new BuildResult.Rejected(BuildFailure.PlainRejected));

            Assert.Equal(10, LotGateRun.UntilBuilt(Enumerable.Repeat(rejected, 1_000), 5).Count);
            Assert.Equal(3, LotGateRun.UntilBuilt(Enumerable.Repeat(rejected, 3), 5).Count);
            Assert.Empty(LotGateRun.UntilBuilt(Enumerable.Repeat(rejected, 3), 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => LotGateRun.UntilBuilt(Enumerable.Repeat(rejected, 3), -1));

            // The cap of two slots a level does not overflow for the largest count.
            Assert.Equal(3, LotGateRun.UntilBuilt(Enumerable.Repeat(rejected, 3), int.MaxValue).Count);
        }

        [Fact]
        public void Each_fault_alone_fails_the_gate_run()
        {
            var clean = new GateRun(Campaign, 10, 10, 2, 0, 0, 0, 0, 0, 0, new BuildBudgets(10, 0, ClueChecks.None, 0));
            GateRun[] faulty =
            {
                clean with { LoaderRejects = 1 },
                clean with { Multiple = 1 },
                clean with { OtherUniqueness = 1 },
                clean with { WrongAnswers = 1 },
                clean with { LosingParPaths = 1 },
                clean with { PeakParMismatches = 1 },
                clean with { Budgets = clean.Budgets with { GeneratorFaults = 1 } },
            };

            Assert.True(clean.Passed);
            Assert.All(faulty, run => Assert.False(run.Passed));
        }

        [Fact]
        public void A_text_that_loads_but_is_not_the_canonical_text_does_not_round_trip()
        {
            // The reader takes pillars in any order and the loader keeps them as a set, so the writer puts them back ascending:
            // only the write-back comparison tells the reversed text from the canonical one.
            LotLevel level = Enumerable.Range(30, 20)
                .Select(slot => LotPackBuilder.Build(Campaign, new LevelIndex(slot), Plans.Golden))
                .OfType<BuildResult.Built>()
                .Select(built => built.Level.Level)
                .First(candidate => System.Numerics.BitOperations.PopCount(candidate.Pillars) >= 2);
            string text = LotText.Write(level);
            string pillars = text.Split('\n').Single(line => line.StartsWith("pillars=", StringComparison.Ordinal));
            string reversed = text.Replace(pillars, "pillars=" + string.Join(",", pillars.Substring("pillars=".Length).Split(',').Reverse()), StringComparison.Ordinal);

            var read = Assert.IsType<LotTextResult.Read>(LotText.Read(reversed));
            Assert.IsType<LoadResult.Loaded>(LotLoader.Load(read.Definition));
            Assert.NotEqual(text, reversed);
            Assert.False(LotGateRun.RoundTrips(reversed));
        }

        private static PackSlot Slot(BuiltLevel level) => new(new LevelIndex(0), new BuildResult.Built(level));

        /// <summary>The level with its own PeakPar and par path, as the generator would ship it.</summary>
        private static BuiltLevel Solved(LotLevel level)
        {
            var found = Assert.IsType<PeakParResult.Found>(LotSolver.PeakPar(level, level.Bays.AsCapacity, Ample));
            return new BuiltLevel(level, found.Peak, found.Path, Option.None<DeductionGrade.Graded>());
        }

        /// <summary>The free cars B R Y three times with four bays, these pieces under covers and these tags.</summary>
        private static LotLevel FreeCars(int[]? covered = null, params LotClue[] clues)
        {
            LotDefinition plain = Boards.FreeCars(
                4, Boards.Blue, Boards.Red, Boards.Yellow, Boards.Blue, Boards.Red, Boards.Yellow, Boards.Blue, Boards.Red, Boards.Yellow);
            var vehicles = new List<VehicleSpec>(plain.Vehicles);
            foreach (int piece in covered ?? System.Array.Empty<int>())
            {
                vehicles[piece] = vehicles[piece] with { StartsCovered = true };
            }

            return Boards.Load(plain with { Vehicles = ReadOnlyArray.CopyOf(vehicles), Clues = ReadOnlyArray.CopyOf(clues) });
        }

        private static ReadOnlyArray<Exit> Exits(params int[] pieces) => ReadOnlyArray.CopyOf(pieces.Select(piece => new Exit(new PieceId((byte)piece))));
    }
}
