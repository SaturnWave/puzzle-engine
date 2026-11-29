using System.Linq;
using PuzzleCore.Gen;
using PuzzleCore.Jam;
using PuzzleCore.Randomness;
using PuzzleCore.Search;
using PuzzleCore.Tests.Jam;
using PuzzleCore.Tests.Support;
using Xunit;

namespace PuzzleCore.Tests.Gen
{
    /// <summary>
    /// The engineering gate's run over a pack's first slots (P9): the campaign's first levels pass every check, and each
    /// kind of failure it looks for is counted when a level has it.
    /// </summary>
    public sealed class LotGateRunTests
    {
        private static readonly PackId Campaign = PackId.Parse("campaign-jam").Or(default);

        [Fact]
        public void The_campaigns_first_slots_pass_every_check()
        {
            ReadOnlyArray<PackSlot> slots = LotGateRun.Build(Campaign, Plans.Golden, 30);

            GateRun run = LotGateRun.Check(Campaign, slots);

            // Slots 20 to 29 hold the first covered levels: 24 and 29 (every slot from 20 with index mod 5 = 4).
            Assert.Equal(new GateRun(Campaign, 30, 30, 2, 0, 0, 0, 0, 0), run);
            Assert.True(run.Passed);
        }

        [Fact]
        public void A_wrong_peak_par_a_par_path_that_loses_and_clues_with_two_answers_are_each_counted()
        {
            BuiltLevel good = Assert.IsType<BuildResult.Built>(LotGateRun.Build(Campaign, Plans.Golden, 1)[0].Result).Level;
            LotLevel twoAnswers = Boards.FreeCarsWithCoversOn(0, 1);
            var found = Assert.IsType<PeakParResult.Found>(LotSolver.PeakPar(twoAnswers, twoAnswers.Bays.AsCapacity, new NodeBudget(1_000_000)));
            // Free cars B R Y three times with four bays: B R B B, R R, Y Y Y wins with a peak of 4, though 3 bays can win.
            LotLevel freeCars = Boards.Load(Boards.FreeCars(
                4, Boards.Blue, Boards.Red, Boards.Yellow, Boards.Blue, Boards.Red, Boards.Yellow, Boards.Blue, Boards.Red, Boards.Yellow));
            ReadOnlyArray<Exit> peakOfFour = ReadOnlyArray.CopyOf(new[] { 0, 1, 3, 6, 4, 7, 2, 5, 8 }.Select(piece => new Exit(new PieceId((byte)piece))));

            // The second level's par path plays its last exit twice: the replay refuses it, and its peak is still PeakPar.
            ReadOnlyArray<PackSlot> slots = ReadOnlyArray.Of(
                Slot(0, good with { PeakPar = new CapacityCount(good.PeakPar.Value + 1) }),
                Slot(1, good with { ParPath = ReadOnlyArray.CopyOf(good.ParPath.Append(good.ParPath[good.ParPath.Count - 1])) }),
                Slot(2, new BuiltLevel(twoAnswers, found.Peak, found.Path, Option.None<DeductionGrade.Graded>())),
                new PackSlot(new LevelIndex(3), new BuildResult.Rejected(BuildFailure.PlainRejected)),
                Slot(4, new BuiltLevel(freeCars, new CapacityCount(4), peakOfFour, Option.None<DeductionGrade.Graded>())),
                Slot(5, new BuiltLevel(freeCars, new CapacityCount(3), peakOfFour, Option.None<DeductionGrade.Graded>())));

            GateRun run = LotGateRun.Check(Campaign, slots);

            // Slot 4 claims a PeakPar of 4 that only the min-peak search refutes; slot 5 claims the right 3 with a path that peaks at 4.
            Assert.Equal(4, LotSolver.PeakOf(freeCars, peakOfFour));
            Assert.Equal(new GateRun(Campaign, 6, 5, 1, 0, 1, 0, 1, 3), run);
            Assert.False(run.Passed);
        }

        private static PackSlot Slot(int index, BuiltLevel level) => new(new LevelIndex(index), new BuildResult.Built(level));
    }
}
