using System;
using PuzzleCore.Packs;
using PuzzleCore.Randomness;
using PuzzleCore.Records;
using Xunit;

namespace PuzzleCore.Tests.Core
{
    /// <summary>
    /// The pc-pack-map file (Q120, Q155): its canonical text, the strict reader and the rules a map keeps. The hand-made map
    /// has one slot of each change: slot 3 kept, slot 7 dropped, slot 24 added.
    /// </summary>
    public sealed class PackMapJsonTests
    {
        private const string Slots = "\"slots\":[{\"change\":\"Kept\",\"slot\":3},{\"change\":\"Dropped\",\"slot\":7},{\"change\":\"Added\",\"slot\":24}]";

        private const string CanonicalText =
            "{\"format\":\"pc-pack-map\",\"formatVersion\":1,\"game\":\"Jam\",\"newPackVersion\":2,\"oldPackVersion\":1,"
            + "\"packId\":\"pack-test\"," + Slots + "}";

        private static readonly PackId Pack = PackId.Parse("pack-test").Or(default);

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
            string loose = "{ \"slots\": [ { \"change\": \"Kept\", \"slot\": 3 } ],\n"
                + " \"newPackVersion\": 5, \"packId\": \"pack-test\", \"oldPackVersion\": 4,\n"
                + " \"game\": \"Sort\", \"formatVersion\": 1, \"format\": \"pc-pack-map\" }";

            PackMap map = Assert.IsType<PackMapReadResult.Read>(PackMapJson.Read(loose)).Map;

            Assert.Equal((GameKind.Sort, Pack, new PackVersion(4), new PackVersion(5)), (map.Game, map.Pack, map.OldVersion, map.NewVersion));
            Assert.Equal(new[] { Slot(3, SlotChange.Kept) }, map.Slots);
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
        [InlineData("\"packId\":\"pack-test\"", "\"packId\":\"Pack_Test\"", "$.packId")]
        [InlineData("\"packId\":\"pack-test\"", "\"packId\":7", "$.packId")]
        [InlineData("\"oldPackVersion\":1", "\"oldPackVersion\":0", "$.oldPackVersion")]
        [InlineData("\"newPackVersion\":2", "\"newPackVersion\":0", "$.newPackVersion")]
        [InlineData(",\"oldPackVersion\":1", "", "$.oldPackVersion")]
        [InlineData("\"slots\":[", "\"extra\":1,\"slots\":[", "$.extra")]
        [InlineData(",\"slots\":[", ",\"slots\":7,\"was\":[", "$.slots")]
        [InlineData("{\"change\":\"Dropped\",\"slot\":7}", "7", "$.slots[1]")]
        [InlineData("\"slot\":24}", "\"slot\":24,\"kind\":\"Plan\"}", "$.slots[2].kind")]
        [InlineData("\"slot\":3}", "\"slot\":-3}", "$.slots[0].slot")]
        [InlineData(",\"slot\":7}", "}", "$.slots[1].slot")]
        [InlineData("\"change\":\"Dropped\"", "\"change\":\"Gone\"", "$.slots[1].change")]
        [InlineData("\"change\":\"Added\"", "\"change\":2", "$.slots[2].change")]
        [InlineData("{\"change\":\"Added\",", "{", "$.slots[2].change")]
        // The rules of a map, reported where they break.
        [InlineData("\"newPackVersion\":2", "\"newPackVersion\":1", "$.newPackVersion")]
        [InlineData("\"newPackVersion\":2", "\"newPackVersion\":3", "$.newPackVersion")]
        [InlineData("\"slot\":7}", "\"slot\":2}", "$.slots[1].slot")]
        [InlineData("\"slot\":7}", "\"slot\":3}", "$.slots[1].slot")]
        public void A_bad_map_is_refused_at_its_json_path(string part, string replacement, string path)
        {
            Assert.Contains(part, CanonicalText, StringComparison.Ordinal);
            string text = CanonicalText.Replace(part, replacement, StringComparison.Ordinal);

            var invalid = Assert.IsType<PackMapReadResult.Invalid>(PackMapJson.Read(text));

            Assert.Equal(path, invalid.Problems[0].Path);
        }

        [Fact]
        public void A_map_without_its_slots_is_refused_at_the_slots()
        {
            string text = CanonicalText.Replace("," + Slots, string.Empty, StringComparison.Ordinal);

            var invalid = Assert.IsType<PackMapReadResult.Invalid>(PackMapJson.Read(text));

            Assert.Equal("$.slots", Assert.Single(invalid.Problems).Path);
        }

        [Fact]
        public void A_slot_too_far_on_for_a_level_id_is_refused_at_the_slot()
        {
            // A 60-letter pack id leaves no room for "-0024": the level id would have 65 characters.
            string longPack = new string('p', 60);
            string text = CanonicalText.Replace("\"packId\":\"pack-test\"", "\"packId\":\"" + longPack + "\"", StringComparison.Ordinal);

            var invalid = Assert.IsType<PackMapReadResult.Invalid>(PackMapJson.Read(text));

            Assert.Equal("$.slots[0].slot", invalid.Problems[0].Path);
            AssertRefused("slots", () => Map_(pack: PackId.Parse(longPack).Or(default)));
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
            AssertRefused("pack", () => Map_(pack: default(PackId)));
            AssertRefused("oldVersion", () => Map_(oldVersion: default(PackVersion)));
            AssertRefused("newVersion", () => Map_(newVersion: default(PackVersion)));
            AssertRefused("newVersion", () => Map_(newVersion: PackVersion.First));
            AssertRefused("newVersion", () => Map_(newVersion: new PackVersion(3)));
        }

        [Fact]
        public void The_constructor_refuses_slots_out_of_order()
        {
            AssertRefused("slots", () => Map_(slots: ReadOnlyArray.Of(Slot(7, SlotChange.Kept), Slot(3, SlotChange.Kept))));
            AssertRefused("slots", () => Map_(slots: ReadOnlyArray.Of(Slot(3, SlotChange.Kept), Slot(3, SlotChange.Added))));
        }

        [Fact]
        public void A_slot_s_change_is_kept_dropped_or_added()
        {
            ArgumentException refusal = Assert.ThrowsAny<ArgumentException>(() => Slot(3, (SlotChange)3));

            Assert.Equal("change", refusal.ParamName);
        }

        private static PackMap HandMade() => Map_(slots: ReadOnlyArray.Of(
            Slot(3, SlotChange.Kept),
            Slot(7, SlotChange.Dropped),
            Slot(24, SlotChange.Added)));

        /// <summary>A map of slot 3, kept from version 1 to version 2, with one part changed.</summary>
        private static PackMap Map_(
            GameKind game = GameKind.Jam,
            PackId? pack = null,
            PackVersion? oldVersion = null,
            PackVersion? newVersion = null,
            ReadOnlyArray<PackMapSlot>? slots = null) => new(
            game,
            pack ?? Pack,
            oldVersion: oldVersion ?? PackVersion.First,
            newVersion: newVersion ?? new PackVersion(2),
            slots: slots ?? ReadOnlyArray.Of(Slot(3, SlotChange.Kept)));

        private static PackMapSlot Slot(int slot, SlotChange change) => new(new LevelIndex(slot), change);

        private static void AssertRefused(string parameter, Func<PackMap> build)
        {
            ArgumentException refusal = Assert.ThrowsAny<ArgumentException>(() => build());

            Assert.Equal(parameter, refusal.ParamName);
        }
    }
}
