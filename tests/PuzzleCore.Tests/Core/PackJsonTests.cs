using System;
using PuzzleCore.Json;
using PuzzleCore.Packs;
using PuzzleCore.Randomness;
using PuzzleCore.Records;
using Xunit;

namespace PuzzleCore.Tests.Core
{
    /// <summary>
    /// The pc-pack container (P7, Q29, TC14): its canonical text, the strict reader and the rules a pack keeps. The level
    /// texts here are stand-ins: the container is game-neutral, and the game's loader reads them.
    /// </summary>
    public sealed class PackJsonTests
    {
        // SHA-256 of the texts, computed with Python's hashlib; "abc" is also the NIST example.
        private const string AbcSha = "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad";
        private const string TwoLinesSha = "7e18f737311b2dc3b2f269dd78396b0351f14fb66efa879f768cb23181883c78";
        private const string AbcOldSha = "434772b941cf111154cce20dba78a222464954bd4dcf972482a966e53bfb01b9";
        private const string LaterSha = "1d9283d848ea941ace1fe0d2378ef8b70056a0d4d1648b95a322d90163e78285";

        private static readonly PackId Pack = PackId.Parse("pack-test").Or(default);

        private const string CanonicalText =
            "{\"format\":\"pc-pack\",\"formatVersion\":1,\"game\":\"Jam\",\"generatorVersion\":3,\"levels\":["
            + "{\"fingerprint\":\"" + AbcSha + "\",\"levelId\":\"pack-test-0003\",\"slot\":3,\"text\":\"abc\"},"
            + "{\"fingerprint\":\"" + TwoLinesSha + "\",\"levelId\":\"pack-test-0024\",\"slot\":24,\"text\":\"a\\u000ab\"}],"
            + "\"packId\":\"pack-test\",\"packVersion\":2,\"retired\":["
            + "{\"fingerprint\":\"" + AbcOldSha + "\",\"levelId\":\"pack-test-0003\",\"slot\":3,\"text\":\"abc old\"},"
            + "{\"fingerprint\":\"" + LaterSha + "\",\"levelId\":\"pack-test-0007\",\"slot\":7,\"text\":\"later\"}],"
            + "\"rulesVersion\":1}";

        [Fact]
        public void A_level_s_fingerprint_is_the_sha256_of_its_utf8_text()
        {
            Assert.Equal(AbcSha, LevelFingerprint.OfText("abc").Hex);
            Assert.Equal(TwoLinesSha, LevelFingerprint.OfText("a\nb").Hex);
        }

        [Fact]
        public void A_pack_is_written_as_canonical_json()
        {
            Assert.Equal(CanonicalText, PackJson.Write(HandMade()));
        }

        [Fact]
        public void The_canonical_text_reads_back_as_the_same_pack()
        {
            var read = Assert.IsType<PackReadResult.Read>(PackJson.Read(CanonicalText));

            Assert.Equal(HandMade(), read.File);
        }

        [Fact]
        public void The_reader_takes_any_whitespace_and_member_order()
        {
            string loose = "{ \"retired\": [], \"rulesVersion\": 1, \"packVersion\": 1, \"packId\": \"pack-test\",\n"
                + " \"levels\": [ { \"text\": \"abc\", \"slot\": 3, \"levelId\": \"pack-test-0003\", \"fingerprint\": \"" + AbcSha + "\" } ],\n"
                + " \"generatorVersion\": 1, \"game\": \"Sort\", \"formatVersion\": 1, \"format\": \"pc-pack\" }";

            PackFile file = Assert.IsType<PackReadResult.Read>(PackJson.Read(loose)).File;

            Assert.Equal((GameKind.Sort, Pack, PackVersion.First, 1, new GeneratorVersion(1)), (file.Game, file.Pack, file.PackVersion, file.RulesVersion, file.GeneratorVersion));
            Assert.Equal(new[] { Level(3, "abc") }, file.Levels);
            Assert.Empty(file.Retired);
        }

        [Fact]
        public void A_pack_may_have_no_levels()
        {
            var empty = new PackFile(GameKind.Jam, Pack, PackVersion.First, 1, new GeneratorVersion(1), levels: default, retired: default);

            Assert.Equal(empty, Assert.IsType<PackReadResult.Read>(PackJson.Read(PackJson.Write(empty))).File);
        }

        [Fact]
        public void Another_format_version_is_unsupported()
        {
            string later = CanonicalText.Replace("\"formatVersion\":1", "\"formatVersion\":2", StringComparison.Ordinal);

            Assert.IsType<PackReadResult.UnsupportedVersion>(PackJson.Read(later));
        }

        [Theory]
        [InlineData("\"format\":\"pc-pack\"", "\"format\":\"pc-record\"", "$.format")]
        [InlineData("\"formatVersion\":1", "\"formatVersion\":\"1\"", "$.formatVersion")]
        [InlineData("\"game\":\"Jam\"", "\"game\":\"Block\"", "$.game")]
        [InlineData("\"packId\":\"pack-test\"", "\"packId\":\"Pack_Test\"", "$.packId")]
        [InlineData("\"packVersion\":2", "\"packVersion\":0", "$.packVersion")]
        [InlineData("\"rulesVersion\":1", "\"rulesVersion\":0", "$.rulesVersion")]
        [InlineData("\"generatorVersion\":3", "\"generatorVersion\":0", "$.generatorVersion")]
        [InlineData(",\"rulesVersion\":1", "", "$.rulesVersion")]
        [InlineData("\"rulesVersion\":1}", "\"rulesVersion\":1,\"extra\":1}", "$.extra")]
        [InlineData("\"text\":\"abc\"}", "\"text\":\"abc\",\"kind\":\"Plan\"}", "$.levels[0].kind")]
        [InlineData(",\"text\":\"abc\"}", "}", "$.levels[0].text")]
        [InlineData("\"slot\":3,\"text\":\"abc\"}", "\"slot\":-3,\"text\":\"abc\"}", "$.levels[0].slot")]
        [InlineData("\"levelId\":\"pack-test-0003\",\"slot\":3,\"text\":\"abc\"}", "\"levelId\":\"PACK\",\"slot\":3,\"text\":\"abc\"}", "$.levels[0].levelId")]
        [InlineData("\"fingerprint\":\"" + AbcSha + "\"", "\"fingerprint\":\"ABC\"", "$.levels[0].fingerprint")]
        // The rules of a pack, reported at the entry that breaks them.
        [InlineData("\"levelId\":\"pack-test-0003\",\"slot\":3,\"text\":\"abc\"}", "\"levelId\":\"pack-test-0004\",\"slot\":3,\"text\":\"abc\"}", "$.levels[0].levelId")]
        [InlineData("\"levelId\":\"pack-test-0024\",\"slot\":24", "\"levelId\":\"pack-test-0003\",\"slot\":3", "$.levels[1].slot")]
        [InlineData("\"text\":\"abc\"}", "\"text\":\"abd\"}", "$.levels[0].fingerprint")]
        [InlineData("\"text\":\"abc\"}", "\"text\":\"\"}", "$.levels[0].text")]
        [InlineData("\"fingerprint\":\"" + AbcOldSha + "\",\"levelId\":\"pack-test-0003\",\"slot\":3,\"text\":\"abc old\"", "\"fingerprint\":\"" + AbcSha + "\",\"levelId\":\"pack-test-0003\",\"slot\":3,\"text\":\"abc\"", "$.retired[0].fingerprint")]
        [InlineData("\"levelId\":\"pack-test-0007\",\"slot\":7", "\"levelId\":\"pack-test-0002\",\"slot\":2", "$.retired[1].slot")]
        public void A_bad_pack_is_refused_at_its_json_path(string part, string replacement, string path)
        {
            Assert.Contains(part, CanonicalText, StringComparison.Ordinal);
            string text = CanonicalText.Replace(part, replacement, StringComparison.Ordinal);

            var invalid = Assert.IsType<PackReadResult.Invalid>(PackJson.Read(text));

            Assert.Equal(path, invalid.Problems[0].Path);
        }

        [Theory]
        [InlineData("not json", "$")]
        [InlineData("[]", "$")]
        public void Text_that_is_no_pack_object_is_refused_at_the_root(string text, string path)
        {
            var invalid = Assert.IsType<PackReadResult.Invalid>(PackJson.Read(text));

            Assert.Equal(path, Assert.Single(invalid.Problems).Path);
        }

        [Fact]
        public void The_constructor_refuses_a_header_it_cannot_write()
        {
            AssertRefused("game", () => Pack_(game: (GameKind)9));
            AssertRefused("pack", () => Pack_(pack: default(PackId)));
            AssertRefused("packVersion", () => Pack_(packVersion: default(PackVersion)));
            AssertRefused("rulesVersion", () => Pack_(rulesVersion: 0));
            AssertRefused("generatorVersion", () => Pack_(generatorVersion: default(GeneratorVersion)));
        }

        [Fact]
        public void The_constructor_refuses_levels_that_break_the_rules_naming_their_list()
        {
            PackLevel three = Level(3, "abc");
            PackLevel seven = Level(7, "later");

            AssertRefused("levels", () => Pack_(levels: ReadOnlyArray.Of(seven, three)));
            AssertRefused("levels", () => Pack_(levels: ReadOnlyArray.Of(three, Level(3, "abc old"))));
            AssertRefused("levels", () => Pack_(levels: ReadOnlyArray.Of(three with { Slot = new LevelIndex(4) })));
            AssertRefused("levels", () => Pack_(levels: ReadOnlyArray.Of(three with { Text = "abd" })));
            AssertRefused("levels", () => Pack_(levels: ReadOnlyArray.Of(three with { Fingerprint = default })));
            AssertRefused("levels", () => Pack_(levels: ReadOnlyArray.Of(Level(3, string.Empty))));
            AssertRefused("levels", () => Pack_(levels: ReadOnlyArray.Of(three with { Text = "\ud800", Fingerprint = LevelFingerprint.OfText("\ud800") })));
            AssertRefused("retired", () => Pack_(retired: ReadOnlyArray.Of(seven, three)));
            AssertRefused("retired", () => Pack_(levels: ReadOnlyArray.Of(three), retired: ReadOnlyArray.Of(three)));
            AssertRefused("retired", () => Pack_(retired: ReadOnlyArray.Of(three, three)));
        }

        [Fact]
        public void Retired_revisions_of_one_slot_are_kept_together()
        {
            PackFile file = Pack_(levels: ReadOnlyArray.Of(Level(3, "abc")), retired: ReadOnlyArray.Of(Level(3, "abc old"), Level(3, "later")));

            Assert.Equal(2, file.Retired.Count);
        }

        [Fact]
        public void Pack_and_generator_versions_start_at_one()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new PackVersion(0));
            Assert.Throws<ArgumentOutOfRangeException>(() => new PackVersion(-1));
            Assert.Throws<ArgumentOutOfRangeException>(() => new GeneratorVersion(0));
            Assert.Throws<ArgumentOutOfRangeException>(() => new GeneratorVersion(-1));
            Assert.Equal(new PackVersion(1), PackVersion.First);
            Assert.Equal(("7", "12"), (new PackVersion(7).ToString(), new GeneratorVersion(12).ToString()));
            Assert.True(new GeneratorVersion(2) == new GeneratorVersion(2) && new GeneratorVersion(2) != new GeneratorVersion(3));
        }

        private static PackFile HandMade() => new(
            GameKind.Jam,
            Pack,
            new PackVersion(2),
            rulesVersion: 1,
            new GeneratorVersion(3),
            levels: ReadOnlyArray.Of(Level(3, "abc"), Level(24, "a\nb")),
            retired: ReadOnlyArray.Of(Level(3, "abc old"), Level(7, "later")));

        /// <summary>A pack of slot 3 with one part changed.</summary>
        private static PackFile Pack_(
            GameKind game = GameKind.Jam,
            PackId? pack = null,
            PackVersion? packVersion = null,
            int rulesVersion = 1,
            GeneratorVersion? generatorVersion = null,
            ReadOnlyArray<PackLevel>? levels = null,
            ReadOnlyArray<PackLevel>? retired = null) => new(
            game,
            pack ?? Pack,
            packVersion ?? PackVersion.First,
            rulesVersion,
            generatorVersion ?? new GeneratorVersion(1),
            levels: levels ?? ReadOnlyArray.Of(Level(3, "abc")),
            retired: retired ?? ReadOnlyArray.Empty<PackLevel>());

        private static PackLevel Level(int slot, string text) => new(
            LevelId.For(Pack, new LevelIndex(slot)).Or(default),
            new LevelIndex(slot),
            LevelFingerprint.OfText(text),
            text);

        private static void AssertRefused(string parameter, Func<PackFile> build)
        {
            ArgumentException refusal = Assert.ThrowsAny<ArgumentException>(() => build());

            Assert.Equal(parameter, refusal.ParamName);
        }
    }
}
