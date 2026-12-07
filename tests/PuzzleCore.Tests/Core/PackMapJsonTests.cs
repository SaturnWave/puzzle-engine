using System;
using PuzzleCore.Packs;
using PuzzleCore.Randomness;
using PuzzleCore.Records;
using Xunit;

namespace PuzzleCore.Tests.Core
{
    /// <summary>
    /// The pc-pack-map file (Q120): its canonical text, the strict reader and the rules a map keeps. The hand-made map has
    /// one slot of each kind: slot 3 mapped, slot 7 dropped, slot 24 added.
    /// </summary>
    public sealed class PackMapJsonTests
    {
        private const string CanonicalText =
            "{\"format\":\"pc-pack-map\",\"formatVersion\":1,\"game\":\"Jam\","
            + "\"newPackId\":\"pack-test-2\",\"newPackVersion\":2,\"oldPackId\":\"pack-test\",\"oldPackVersion\":1,\"slots\":["
            + "{\"newLevelId\":\"pack-test-2-0003\",\"oldLevelId\":\"pack-test-0003\",\"slot\":3},"
            + "{\"oldLevelId\":\"pack-test-0007\",\"slot\":7},"
            + "{\"newLevelId\":\"pack-test-2-0024\",\"slot\":24}]}";

        private static readonly PackId OldPack = PackId.Parse("pack-test").Or(default);
        private static readonly PackId NewPack = PackId.Parse("pack-test-2").Or(default);

        [Fact]
        public void A_map_is_written_as_canonical_json()
        {
            Assert.Equal(CanonicalText, PackMapJson.Write(HandMade()));
        }

        [Fact]
        public void The_canonical_text_reads_back_as_the_same_map()
        {
            var read = Assert.IsType<PackMapReadResult.Read>(PackMapJson.Read(CanonicalText));

            Assert.Equal(HandMade(), read.Map);
        }

        [Fact]
        public void The_reader_takes_any_whitespace_and_member_order()
        {
            string loose = "{ \"slots\": [ { \"slot\": 3, \"oldLevelId\": \"pack-test-0003\", \"newLevelId\": \"pack-test-2-0003\" } ],\n"
                + " \"oldPackVersion\": 4, \"oldPackId\": \"pack-test\", \"newPackVersion\": 9, \"newPackId\": \"pack-test-2\",\n"
                + " \"game\": \"Sort\", \"formatVersion\": 1, \"format\": \"pc-pack-map\" }";

            PackMap map = Assert.IsType<PackMapReadResult.Read>(PackMapJson.Read(loose)).Map;

            Assert.Equal((GameKind.Sort, OldPack, new PackVersion(4), NewPack, new PackVersion(9)), (map.Game, map.OldPack, map.OldVersion, map.NewPack, map.NewVersion));
            Assert.Equal(new PackMapSlot[] { Mapped(3) }, map.Slots);
        }

        [Fact]
        public void A_map_may_have_no_slots()
        {
            PackMap empty = Map_(slots: default(ReadOnlyArray<PackMapSlot>));

            Assert.Equal(empty, Assert.IsType<PackMapReadResult.Read>(PackMapJson.Read(PackMapJson.Write(empty))).Map);
        }

        [Fact]
        public void Another_format_version_is_unsupported()
        {
            string later = CanonicalText.Replace("\"formatVersion\":1", "\"formatVersion\":2", StringComparison.Ordinal);

            Assert.IsType<PackMapReadResult.UnsupportedVersion>(PackMapJson.Read(later));
        }

        [Theory]
        [InlineData("\"format\":\"pc-pack-map\"", "\"format\":\"pc-pack\"", "$.format")]
        [InlineData("\"formatVersion\":1", "\"formatVersion\":\"1\"", "$.formatVersion")]
        [InlineData("\"game\":\"Jam\"", "\"game\":\"Block\"", "$.game")]
        [InlineData("\"oldPackId\":\"pack-test\"", "\"oldPackId\":\"Pack_Test\"", "$.oldPackId")]
        [InlineData("\"newPackId\":\"pack-test-2\"", "\"newPackId\":7", "$.newPackId")]
        [InlineData("\"oldPackVersion\":1", "\"oldPackVersion\":0", "$.oldPackVersion")]
        [InlineData("\"newPackVersion\":2", "\"newPackVersion\":0", "$.newPackVersion")]
        [InlineData(",\"oldPackVersion\":1", "", "$.oldPackVersion")]
        [InlineData("\"slots\":[", "\"extra\":1,\"slots\":[", "$.extra")]
        [InlineData("{\"oldLevelId\":\"pack-test-0007\",\"slot\":7}", "7", "$.slots[1]")]
        [InlineData("\"slot\":24}", "\"slot\":24,\"kind\":\"Plan\"}", "$.slots[2].kind")]
        [InlineData("\"slot\":3}", "\"slot\":-3}", "$.slots[0].slot")]
        [InlineData(",\"slot\":7}", "}", "$.slots[1].slot")]
        [InlineData("\"oldLevelId\":\"pack-test-0007\"", "\"oldLevelId\":\"PACK\"", "$.slots[1].oldLevelId")]
        [InlineData("\"newLevelId\":\"pack-test-2-0024\"", "\"newLevelId\":24", "$.slots[2].newLevelId")]
        [InlineData("{\"newLevelId\":\"pack-test-2-0024\",\"slot\":24}", "{\"slot\":24}", "$.slots[2]")]
        // The rules of a map, reported where they break.
        [InlineData("\"newPackId\":\"pack-test-2\"", "\"newPackId\":\"pack-test\"", "$.newPackId")]
        [InlineData("\"newPackVersion\":2", "\"newPackVersion\":1", "$.newPackVersion")]
        [InlineData("{\"oldLevelId\":\"pack-test-0007\",\"slot\":7}", "{\"oldLevelId\":\"pack-test-0002\",\"slot\":2}", "$.slots[1].slot")]
        [InlineData("\"oldLevelId\":\"pack-test-0003\"", "\"oldLevelId\":\"pack-test-0004\"", "$.slots[0].oldLevelId")]
        [InlineData("\"newLevelId\":\"pack-test-2-0024\"", "\"newLevelId\":\"pack-test-0024\"", "$.slots[2].newLevelId")]
        public void A_bad_map_is_refused_at_its_json_path(string part, string replacement, string path)
        {
            Assert.Contains(part, CanonicalText, StringComparison.Ordinal);
            string text = CanonicalText.Replace(part, replacement, StringComparison.Ordinal);

            var invalid = Assert.IsType<PackMapReadResult.Invalid>(PackMapJson.Read(text));

            Assert.Equal(path, invalid.Problems[0].Path);
        }

        [Theory]
        [InlineData("not json", "$")]
        [InlineData("[]", "$")]
        public void Text_that_is_no_map_object_is_refused_at_the_root(string text, string path)
        {
            var invalid = Assert.IsType<PackMapReadResult.Invalid>(PackMapJson.Read(text));

            Assert.Equal(path, Assert.Single(invalid.Problems).Path);
        }

        [Fact]
        public void The_constructor_refuses_a_header_it_cannot_write()
        {
            AssertRefused("game", () => Map_(game: (GameKind)9));
            AssertRefused("oldPack", () => Map_(oldPack: default(PackId)));
            AssertRefused("newPack", () => Map_(newPack: default(PackId)));
            AssertRefused("newPack", () => Map_(newPack: OldPack, slots: ReadOnlyArray.Empty<PackMapSlot>()));
            AssertRefused("oldVersion", () => Map_(oldVersion: default(PackVersion)));
            AssertRefused("newVersion", () => Map_(newVersion: default(PackVersion)));
            AssertRefused("newVersion", () => Map_(newVersion: new PackVersion(1)));
        }

        [Fact]
        public void The_constructor_refuses_slots_that_break_the_rules()
        {
            AssertRefused("slots", () => Map_(slots: ReadOnlyArray.Of<PackMapSlot>(Mapped(7), Mapped(3))));
            AssertRefused("slots", () => Map_(slots: ReadOnlyArray.Of<PackMapSlot>(Mapped(3), Mapped(3))));
            AssertRefused("slots", () => Map_(slots: ReadOnlyArray.Of<PackMapSlot>(new PackMapSlot.Mapped(new LevelIndex(3), Id(OldPack, 4), Id(NewPack, 3)))));
            AssertRefused("slots", () => Map_(slots: ReadOnlyArray.Of<PackMapSlot>(new PackMapSlot.Dropped(new LevelIndex(3), Id(NewPack, 3)))));
            AssertRefused("slots", () => Map_(slots: ReadOnlyArray.Of<PackMapSlot>(new PackMapSlot.Added(new LevelIndex(3), Id(OldPack, 3)))));
        }

        private static PackMap HandMade() => Map_(slots: ReadOnlyArray.Of<PackMapSlot>(
            Mapped(3),
            new PackMapSlot.Dropped(new LevelIndex(7), Id(OldPack, 7)),
            new PackMapSlot.Added(new LevelIndex(24), Id(NewPack, 24))));

        /// <summary>A map of slot 3 with one part changed.</summary>
        private static PackMap Map_(
            GameKind game = GameKind.Jam,
            PackId? oldPack = null,
            PackVersion? oldVersion = null,
            PackId? newPack = null,
            PackVersion? newVersion = null,
            ReadOnlyArray<PackMapSlot>? slots = null) => new(
            game,
            oldPack: oldPack ?? OldPack,
            oldVersion: oldVersion ?? PackVersion.First,
            newPack: newPack ?? NewPack,
            newVersion: newVersion ?? new PackVersion(2),
            slots: slots ?? ReadOnlyArray.Of<PackMapSlot>(Mapped(3)));

        private static PackMapSlot.Mapped Mapped(int slot) => new(new LevelIndex(slot), Id(OldPack, slot), Id(NewPack, slot));

        private static LevelId Id(PackId pack, int slot) => LevelId.For(pack, new LevelIndex(slot)).Or(default);

        private static void AssertRefused(string parameter, Func<PackMap> build)
        {
            ArgumentException refusal = Assert.ThrowsAny<ArgumentException>(() => build());

            Assert.Equal(parameter, refusal.ParamName);
        }
    }
}
