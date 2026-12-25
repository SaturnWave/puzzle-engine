using System;
using System.Linq;
using PuzzleCore.Gen;
using PuzzleCore.Jam;
using PuzzleCore.Packs;
using PuzzleCore.Records;
using PuzzleCore.Tests.Gen;
using Xunit;

namespace PuzzleCore.Tests.Jam
{
    /// <summary>
    /// Covered Lot's pack loader (P7): every level of a Jam pack of this rules version, and every board that an update of the
    /// pack replaced, from canonical pc-lot text that the level loader takes; the first problem stops it.
    /// </summary>
    public sealed class LotPackLoaderTests
    {
        private static readonly PackFile Written = LotPackWriter.ContainerOf(HandMadeGrades.Graded());

        [Fact]
        public void Every_level_of_a_written_pack_is_loaded_in_slot_order()
        {
            LotPack pack = Assert.IsType<LotPackLoadResult.Loaded>(LotPackLoader.Load(Written)).Pack;

            Assert.Equal(HandMadeGrades.TestPack, pack.Pack);
            Assert.Equal(Written.Levels.Select(level => (level.Level, level.Slot)), pack.Levels.Select(level => (level.Level, level.Slot)));
            Assert.Equal(Written.Levels.Select(level => level.Text), pack.Levels.Select(level => LotText.Write(level.Lot)));
            Assert.Empty(pack.Retired);
        }

        [Fact]
        public void The_boards_that_an_update_replaced_are_loaded_beside_the_levels()
        {
            // At the first slot stood what is the second level's board now.
            PackLevel replaced = Revised(Written.Levels[0], Written.Levels[1].Text);

            LotPack pack = Assert.IsType<LotPackLoadResult.Loaded>(LotPackLoader.Load(Pack(Written.Game, Written.RulesVersion, Written.Levels, ReadOnlyArray.Of(replaced)))).Pack;

            Assert.Equal(Written.Levels.Select(level => level.Text), pack.Levels.Select(level => LotText.Write(level.Lot)));
            Assert.Equal(new[] { (replaced.Level, replaced.Slot, replaced.Text) }, pack.Retired.Select(board => (board.Level, board.Slot, LotText.Write(board.Lot))));
        }

        [Fact]
        public void A_replaced_board_whose_text_the_engine_does_not_take_is_named()
        {
            PackLevel replaced = Revised(Written.Levels[0], "not pc-lot");

            Assert.Equal(
                new LotPackLoadResult.Rejected(LotPackProblem.UnreadableText, Option.Some(replaced.Level)),
                LotPackLoader.Load(Pack(Written.Game, Written.RulesVersion, Written.Levels, ReadOnlyArray.Of(replaced))));
        }

        [Fact]
        public void Another_game_s_pack_or_another_rules_version_is_refused_whole()
        {
            Assert.Equal(
                new LotPackLoadResult.Rejected(LotPackProblem.NotAJamPack, Option.None<LevelId>()),
                LotPackLoader.Load(Pack(GameKind.Sort, Written.RulesVersion, Written.Levels, default)));
            Assert.Equal(
                new LotPackLoadResult.Rejected(LotPackProblem.UnsupportedRulesVersion, Option.None<LevelId>()),
                LotPackLoader.Load(Pack(GameKind.Jam, LotText.RulesVersion + 1, Written.Levels, default)));
        }

        [Theory]
        [InlineData("pc-lot\nr=1\n", "pc-sort\nr=1\n", LotPackProblem.UnreadableText)]
        [InlineData("bays=4", "bays=9", LotPackProblem.RefusedByLoader)]
        [InlineData("pillars=4", "pillars=4,4", LotPackProblem.TextNotCanonical)]
        public void A_level_whose_text_the_engine_does_not_take_is_named(string part, string replacement, LotPackProblem problem)
        {
            // The second level is the covered 6×6 board; the first stays as written.
            PackLevel second = Written.Levels[1];
            Assert.Contains(part, second.Text, StringComparison.Ordinal);
            PackFile broken = Pack(
                Written.Game,
                Written.RulesVersion,
                ReadOnlyArray.Of(Written.Levels[0], Revised(second, second.Text.Replace(part, replacement, StringComparison.Ordinal))),
                default);

            Assert.Equal(new LotPackLoadResult.Rejected(problem, Option.Some(second.Level)), LotPackLoader.Load(broken));
        }

        private static PackLevel Revised(PackLevel level, string text) => level with { Text = text, Fingerprint = LevelFingerprint.OfText(text) };

        private static PackFile Pack(GameKind game, int rulesVersion, ReadOnlyArray<PackLevel> levels, ReadOnlyArray<PackLevel> retired) =>
            new(game, Written.Pack, Written.PackVersion, rulesVersion, Written.GeneratorVersion, levels: levels, retired: retired);
    }
}
