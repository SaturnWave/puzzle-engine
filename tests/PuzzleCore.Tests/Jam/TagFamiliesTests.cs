using System;
using System.Collections.Generic;
using System.Linq;
using PuzzleCore.Jam;
using PuzzleCore.Randomness;
using PuzzleCore.Search;
using PuzzleCore.Tests.Support;
using Xunit;

namespace PuzzleCore.Tests.Jam
{
    /// <summary>
    /// Tag families per cover plan (P10): a cover plan may allow only some of r=1's three families, and the coverer then
    /// tags its levels with those alone. With every family allowed it covers as before; the covered sample pins that.
    /// </summary>
    public sealed class TagFamiliesTests
    {
        private static readonly PackId Pack = PackId.Parse("family-test").Or(default);

        [Fact]
        public void A_set_of_families_holds_those_named_and_no_others()
        {
            TagFamilies notOnly = TagFamilies.Of(new[] { TagFamily.Not, TagFamily.Not }).Or(TagFamilies.All);

            Assert.False(TagFamilies.Of(Array.Empty<TagFamily>()).HasValue);
            Assert.True(notOnly.Contains(TagFamily.Not));
            Assert.False(notOnly.Contains(TagFamily.Ahead));
            Assert.False(notOnly.Contains(TagFamily.Touch));
            Assert.Equal(TagFamilies.All, TagFamilies.Of(new[] { TagFamily.Touch, TagFamily.Ahead, TagFamily.Not }).Or(notOnly));
            Assert.All(Enum.GetValues<TagFamily>(), family => Assert.True(TagFamilies.All.Contains(family)));
        }

        [Theory]
        [InlineData(TagFamily.Not)]
        [InlineData(TagFamily.Ahead)]
        [InlineData(TagFamily.Touch)]
        public void A_family_alone_allows_its_own_tags_and_no_others(TagFamily alone)
        {
            TagFamilies families = TagFamilies.Of(new[] { alone }).Or(TagFamilies.All);
            var piece = new PieceId(3);
            LotClue[] oneOfEach = { new LotClue.Not(piece, new ColourId(1)), new LotClue.Ahead(piece, AheadRelation.Differs), new LotClue.Touch(piece, new ColourId(2), 0) };

            Assert.Equal(new[] { alone }, Enum.GetValues<TagFamily>().Where(families.Contains));
            Assert.Equal(new[] { alone }, oneOfEach.Where(families.Allows).Select(TagFamilies.FamilyOf));
            Assert.NotEqual(TagFamilies.All, families);
        }

        [Fact]
        public void Each_tag_belongs_to_its_family()
        {
            var piece = new PieceId(3);

            Assert.Equal(TagFamily.Not, TagFamilies.FamilyOf(new LotClue.Not(piece, new ColourId(1))));
            Assert.Equal(TagFamily.Ahead, TagFamilies.FamilyOf(new LotClue.Ahead(piece, AheadRelation.Same)));
            Assert.Equal(TagFamily.Touch, TagFamilies.FamilyOf(new LotClue.Touch(piece, new ColourId(2), 1)));
            Assert.False(TagFamilies.Of(new[] { TagFamily.Ahead }).Or(TagFamilies.All).Allows(new LotClue.Not(piece, new ColourId(1))));
        }

        [Theory]
        [InlineData(TagFamily.Not)]
        [InlineData(TagFamily.Ahead, TagFamily.Touch)]
        public void The_coverer_tags_a_level_with_the_allowed_families_alone(params TagFamily[] allowed)
        {
            TagFamilies families = TagFamilies.Of(allowed).Or(TagFamilies.All);
            var plan = new CoverPlan(2, DeductionRung.D1) { TagFamilies = families };
            var covered = new List<LotLevel>();
            for (int index = 0; index < 40; index++)
            {
                var slot = new LevelIndex(index);
                if (LotGenerator.Generate(Pack, slot, Plans.Golden.For(new LevelIndex(30)).Plain) is GenerateResult.Generated plain
                    && LotCoverer.Cover(plain.Lot.Level, Pack, slot, plan) is CoverResult.Covered result)
                {
                    covered.Add(result.Lot.Level);
                }
            }

            Assert.NotEmpty(covered);
            Assert.All(covered.SelectMany(level => level.Clues), clue => Assert.True(families.Allows(clue)));
        }
    }
}
