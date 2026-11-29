using System.Collections.Generic;
using System.Linq;
using PuzzleCore.Jam;
using PuzzleCore.Randomness;
using PuzzleCore.Tests.Support;
using Xunit;
using static PuzzleCore.Tests.Jam.Boards;

namespace PuzzleCore.Tests.Jam
{
    /// <summary>
    /// The novelty gate (P7, TC8): what a level's shape keeps (size, pillars, vehicles, the colour pattern relabelled by
    /// first appearance), the window of the last 20 built levels, and the generator refusing a repeat as a failed try.
    /// Repeats are too rare to meet by chance (none in 2.8 million 5×5 levels), so the tests make the window hold them.
    /// </summary>
    public sealed class NoveltyTests
    {
        private static readonly PackId Pack = PackId.Parse("novelty-test").Or(default);
        private static readonly ColourId Spare = new(6);

        /// <summary>Four cars per row pair, all free: B R Y B R Y B R Y on a 5×5 lot with four bays.</summary>
        private static readonly LotDefinition Board = FreeCars(4, Blue, Red, Yellow, Blue, Red, Yellow, Blue, Red, Yellow);

        [Fact]
        public void Renaming_the_colours_keeps_the_shape()
        {
            LotDefinition swapped = Repainted(Repainted(Repainted(Board, from: Blue, to: Spare), from: Red, to: Blue), from: Spare, to: Red);

            Assert.Equal(ShapeOf(Board), ShapeOf(swapped));
            Assert.Equal(ShapeOf(Board), ShapeOf(Repainted(Board, from: Yellow, to: Spare)));
        }

        [Fact]
        public void Another_colour_pattern_is_another_shape()
        {
            // Pieces 0 and 1 trade colours: B R Y … becomes R B Y …, the same colours in another pattern.
            List<VehicleSpec> vehicles = Board.Vehicles.ToList();
            (vehicles[0], vehicles[1]) = (vehicles[0] with { Colour = Red }, vehicles[1] with { Colour = Blue });

            Assert.NotEqual(ShapeOf(Board), ShapeOf(Board with { Vehicles = ReadOnlyArray.CopyOf(vehicles) }));
        }

        [Fact]
        public void Another_place_facing_length_pillar_or_size_is_another_shape()
        {
            LotShape shape = ShapeOf(Board);

            // Column 2 of every row is free: a car moves into it, turns, grows to three cells, or a pillar stands there.
            Assert.NotEqual(shape, ShapeOf(With(0, car => car with { Anchor = 1 })));
            Assert.NotEqual(shape, ShapeOf(With(0, car => car with { Facing = Facing.East })));
            Assert.NotEqual(shape, ShapeOf(With(0, car => car with { Length = VehicleLength.Three })));
            Assert.NotEqual(shape, ShapeOf(Board with { Pillars = ReadOnlyArray.Of(2) }));
            Assert.NotEqual(shape, ShapeOf(Board with { Height = 6 }));
        }

        [Fact]
        public void Covers_tags_and_bays_do_not_count()
        {
            LotShape shape = ShapeOf(Board);

            Assert.Equal(shape, ShapeOf(Board with { Bays = 5 }));
            Assert.Equal(shape, ShapeOf(With(3, car => car with { StartsCovered = true }) with
            {
                Clues = ReadOnlyArray.Of<LotClue>(new LotClue.Not(new PieceId(3), Red)),
            }));
        }

        [Fact]
        public void The_window_holds_the_last_twenty_shapes()
        {
            List<LotShape> shapes = Enumerable.Range(0, NoveltyWindow.Size + 1).Select(slot => ShapeOf(Alone(slot).Lot.Level)).ToList();

            NoveltyWindow window = shapes.Aggregate(NoveltyWindow.Empty, (before, shape) => before.With(shape));

            Assert.Equal(20, NoveltyWindow.Size);
            Assert.Equal(shapes.Count, shapes.Distinct().Count());
            Assert.False(window.Holds(shapes[0]));
            Assert.All(shapes.Skip(1), shape => Assert.True(window.Holds(shape)));
        }

        [Fact]
        public void Adding_a_shape_leaves_the_window_it_came_from_alone()
        {
            LotShape first = ShapeOf(Alone(0).Lot.Level);
            LotShape second = ShapeOf(Alone(1).Lot.Level);

            NoveltyWindow one = NoveltyWindow.Empty.With(first);
            NoveltyWindow two = one.With(second);

            Assert.False(NoveltyWindow.Empty.Holds(first));
            Assert.False(one.Holds(second));
            Assert.True(two.Holds(first));
        }

        [Fact]
        public void A_window_without_the_level_s_shape_changes_nothing()
        {
            GeneratedLot alone = Alone(0).Lot;
            NoveltyWindow other = NoveltyWindow.Empty.With(ShapeOf(Alone(1).Lot.Level));

            var gated = Assert.IsType<GenerateResult.Generated>(Generate(0, other));

            Assert.Equal((LotText.Write(alone.Level), alone.Tries), (LotText.Write(gated.Lot.Level), gated.Lot.Tries));
        }

        [Fact]
        public void A_level_with_a_recent_shape_costs_its_try()
        {
            GeneratedLot alone = Alone(0).Lot;

            var gated = Assert.IsType<GenerateResult.Generated>(Generate(0, NoveltyWindow.Empty.With(ShapeOf(alone.Level))));

            Assert.True(gated.Lot.Tries > alone.Tries);
            Assert.NotEqual(ShapeOf(alone.Level), ShapeOf(gated.Lot.Level));
        }

        [Fact]
        public void A_slot_whose_every_passing_try_is_recent_is_rejected()
        {
            // Every level the slot's tries can build goes into the window, until none is left: at most one round per try, so
            // a gate that refused nothing would end the loop here and fail below.
            NoveltyWindow window = NoveltyWindow.Empty;
            int passing = 0;
            GenerateResult result = Generate(0, window);
            while (result is GenerateResult.Generated generated && passing < LotGenerator.TriesPerSlot)
            {
                window = window.With(ShapeOf(generated.Lot.Level));
                passing++;
                result = Generate(0, window);
            }

            var rejected = Assert.IsType<GenerateResult.Rejected>(result);

            Assert.True(passing >= 2, "Slot 0 has fewer than two passing tries.");
            Assert.Equal(LotGenerator.TriesPerSlot, rejected.Tries.Count);
            Assert.Equal(passing, rejected.Tries.Count(failure => failure == TryFailure.NotNovel));
        }

        private static LotShape ShapeOf(LotDefinition board) => ShapeOf(Load(board));

        private static LotShape ShapeOf(LotLevel level) => LotShape.Of(level);

        private static LotDefinition With(int piece, System.Func<VehicleSpec, VehicleSpec> change)
        {
            List<VehicleSpec> vehicles = Board.Vehicles.ToList();
            vehicles[piece] = change(vehicles[piece]);
            return Board with { Vehicles = ReadOnlyArray.CopyOf(vehicles) };
        }

        private static GenerateResult.Generated Alone(int slot) => Assert.IsType<GenerateResult.Generated>(
            LotGenerator.Generate(Pack, new LevelIndex(slot), Plans.Golden.For(new LevelIndex(slot)).Plain));

        private static GenerateResult Generate(int slot, NoveltyWindow recent) =>
            LotGenerator.Generate(Pack, new LevelIndex(slot), Plans.Golden.For(new LevelIndex(slot)).Plain, recent);
    }
}
