using System;
using System.Linq;
using PuzzleCore.Jam;
using PuzzleCore.Randomness;
using PuzzleCore.Tests.Support;
using Xunit;

namespace PuzzleCore.Tests.Jam
{
    /// <summary>
    /// A built slot keeps its plain level (P12): on a covered slot, the level the coverer covered, with the same board,
    /// PeakPar and par path and no covers, tags or deduction grade; on a plain slot, none, as its level is plain already.
    /// </summary>
    public sealed class BuildResultPlainTests
    {
        private static readonly PackId GoldenGen = PackId.Parse("golden-gen").Or(default);

        [Fact]
        public void A_plain_slot_keeps_no_plain_level_of_its_own()
        {
            BuildResult.Built built = Assert.IsType<BuildResult.Built>(LotPackBuilder.Build(GoldenGen, new LevelIndex(0), Plans.Golden));

            Assert.False(built.Level.Level.IsCoveredLevel);
            Assert.False(built.Plain.HasValue);
        }

        [Fact]
        public void A_covered_slot_keeps_the_plain_level_the_coverer_covered()
        {
            int slot = Enumerable.Range(0, 100).First(index => Plans.Golden.For(new LevelIndex(index)).Covers.HasValue);
            BuildResult.Built built = Assert.IsType<BuildResult.Built>(LotPackBuilder.Build(GoldenGen, new LevelIndex(slot), Plans.Golden));

            Assert.True(built.Plain.TryGet(out BuiltLevel? plain));
            Assert.True(built.Level.Level.IsCoveredLevel);
            Assert.False(plain!.Level.IsCoveredLevel);
            Assert.Empty(plain.Level.Clues);
            Assert.False(plain.Deduction.HasValue);
            Assert.Equal((built.Level.PeakPar, built.Level.ParPath), (plain.PeakPar, plain.ParPath));
            Assert.Equal(WithoutCovers(LotText.Write(built.Level.Level)), LotText.Write(plain.Level));
        }

        /// <summary>The level's text with its covers and tags lines emptied.</summary>
        private static string WithoutCovers(string text) => string.Join("\n", text.Split('\n').Select(line =>
            line.StartsWith("covers=", StringComparison.Ordinal) ? "covers="
            : line.StartsWith("clues=", StringComparison.Ordinal) ? "clues="
            : line));
    }
}
