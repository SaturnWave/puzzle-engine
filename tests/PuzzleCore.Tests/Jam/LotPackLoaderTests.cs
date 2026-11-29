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
    /// Covered Lot's pack loader (P7): every level of a Jam pack of this rules version, from canonical pc-lot text that the
    /// level loader takes; the first problem stops it.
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
        }

        [Fact]
        public void Retired_revisions_are_not_loaded()
        {
            // A retired revision whose text no loader would take: the pack still loads.
            PackLevel first = Written.Levels[0];
            PackFile withRetired = Pack(Written.Game, Written.RulesVersion, ReadOnlyArray.CopyOf(Written.Levels), ReadOnlyArray.Of(Revised(first, "not pc-lot")));

            Assert.IsType<LotPackLoadResult.Loaded>(LotPackLoader.Load(withRetired));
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
