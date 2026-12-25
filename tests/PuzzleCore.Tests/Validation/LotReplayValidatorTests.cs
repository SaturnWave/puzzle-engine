using System;
using System.Linq;
using PuzzleCore.Jam;
using PuzzleCore.Play;
using PuzzleCore.Randomness;
using PuzzleCore.Records;
using PuzzleCore.Rules;
using PuzzleCore.Tests.Jam;
using PuzzleCore.Tests.Support;
using PuzzleCore.Validation;
using Xunit;
using static PuzzleCore.Tests.Validation.ValidationRecords;

namespace PuzzleCore.Tests.Validation
{
    /// <summary>
    /// The replay validator (P6, TC13): a record's level is found by pack id and level id and its fingerprint compared;
    /// UnknownLevel, UnsupportedVersion and Malformed refuse a record before any replay.
    /// </summary>
    public sealed class LotReplayValidatorTests
    {
        private static readonly ReplayVerdict Unknown = new ReplayVerdict.UnknownLevel();
        private static readonly ReplayVerdict Unsupported = new ReplayVerdict.UnsupportedVersion();

        [Theory]
        [InlineData("six-by-six-win.pc-record.json")]
        [InlineData("six-by-six-rescue.pc-record.json")]
        public void The_golden_win_and_rescue_records_are_valid_wins(string file)
        {
            ReplayVerdict verdict = Validator().Validate(Golden(file));

            Assert.Equal(new ReplayVerdict.Valid(new Outcome.Won(), new MoveCount(9), SpareUsed: false), verdict);
        }

        [Fact]
        public void A_refused_action_stops_the_replay_at_its_index()
        {
            var check = Assert.IsType<LotCheck.Replayed>(Validator().Check(Golden("six-by-six-rewind-across-reveal.pc-record.json")));

            Assert.Equal(new ReplayVerdict.Invalid(new ActionIndex(4), InvalidReason.RewindOutOfRange), check.Verdict);
            Assert.Equal(new MoveCount(4), check.Attempt.Moves);
            Assert.Equal(LotText.Write(SixBySixBoard()), LotText.Write(check.Level));
        }

        [Fact]
        public void A_record_is_replayed_in_its_own_mode()
        {
            string record = Write(
                PackId.Parse("golden-jam").Or(default), "six-by-six", SixBySixBoard(), PlayMode.DailyProof, Move(0), TakeSpare());

            Assert.Equal(
                new ReplayVerdict.Invalid(new ActionIndex(1), InvalidReason.BoosterInCompetitiveMode),
                Validator().Validate(record));
        }

        [Fact]
        public void A_record_of_a_level_no_source_has_is_unknown()
        {
            // Without the golden board registered, nothing has golden-jam / six-by-six.
            var validator = new LotReplayValidator(new LotSlotLevels(Plans.Golden));

            Assert.Equal(Unknown, validator.Validate(Golden("six-by-six-win.pc-record.json")));
        }

        [Fact]
        public void A_record_with_another_fingerprint_is_unknown()
        {
            string record = Golden("six-by-six-win.pc-record.json")
                .Replace(LotTextTests.SixBySixFingerprint, new string('0', LevelFingerprint.Length), StringComparison.Ordinal);

            var check = Assert.IsType<LotCheck.UnknownLevel>(Validator().Check(record));

            Assert.Equal(Unknown, check.Verdict);
        }

        [Fact]
        public void A_built_slot_is_found_by_its_exact_slot_id()
        {
            Assert.Equal(
                new ReplayVerdict.Valid(new Outcome.InPlay(), new MoveCount(0), SpareUsed: false),
                Validator().Validate(Write(CampaignJam, "campaign-jam-0005", BuiltSlot(5), PlayMode.Campaign)));
        }

        [Theory]
        [InlineData("campaign-jam-5")] // fewer than four digits
        [InlineData("campaign-jam-00005")] // padded past four digits
        [InlineData("golden-gen-0005")] // another pack's slot
        [InlineData("campaign-jam-99999999999999999999")] // no slot number this large
        [InlineData("campaign-jam")] // no slot at all
        public void Only_the_exact_slot_id_names_a_built_slot(string levelId)
        {
            // Each record carries slot 5's own fingerprint, so only the id is wrong.
            string record = Write(CampaignJam, levelId, BuiltSlot(5), PlayMode.Campaign);

            Assert.Equal(Unknown, Validator().Validate(record));
        }

        [Fact]
        public void A_slot_the_builder_rejects_has_no_level()
        {
            // campaign-jam slot 62 is rejected (HANDOFF §5).
            Assert.IsType<BuildResult.Rejected>(LotPackBuilder.Build(CampaignJam, new LevelIndex(62), Plans.Golden));
            string record = Write(CampaignJam, "campaign-jam-0062", BuiltSlot(5), PlayMode.Campaign);

            Assert.Equal(Unknown, Validator().Validate(record));
        }

        [Fact]
        public void Two_sources_may_have_different_boards_under_the_same_ids()
        {
            LotLevel first = SixBySixBoard();
            LotLevel second = BuiltSlot(0);
            PackId pack = PackId.Parse("two-sources").Or(default);
            LevelId id = LevelId.Parse("board").Or(default);
            var validator = new LotReplayValidator(
                new HandMadeLotLevels(new HandMadeLotLevel(pack, id, first)),
                new HandMadeLotLevels(new HandMadeLotLevel(pack, id, second)));

            Assert.IsType<ReplayVerdict.Valid>(validator.Validate(Write(pack, "board", first, PlayMode.Campaign)));
            Assert.IsType<ReplayVerdict.Valid>(validator.Validate(Write(pack, "board", second, PlayMode.Campaign)));
            Assert.Equal(Unknown, validator.Validate(Write(pack, "board", BuiltSlot(1), PlayMode.Campaign)));
        }

        [Fact]
        public void A_hand_made_level_answers_only_to_its_own_pack_and_id()
        {
            string record = Golden("six-by-six-win.pc-record.json");

            Assert.Equal(Unknown, Validator().Validate(record.Replace("\"golden-jam\"", "\"golden-sort\"", StringComparison.Ordinal)));
            Assert.Equal(Unknown, Validator().Validate(record.Replace("\"six-by-six\"", "\"six-by-sixx\"", StringComparison.Ordinal)));
        }

        [Fact]
        public void Another_rules_version_is_unsupported_even_for_a_level_no_source_has()
        {
            string record = Golden("six-by-six-win.pc-record.json")
                .Replace("\"rulesVersion\": 1,", "\"rulesVersion\": 2,", StringComparison.Ordinal);

            Assert.Equal(Unsupported, Validator().Validate(record));
            Assert.Equal(Unsupported, new LotReplayValidator().Validate(record));
        }

        [Fact]
        public void Another_record_format_version_is_unsupported()
        {
            string record = Golden("six-by-six-win.pc-record.json")
                .Replace("\"formatVersion\": 1", "\"formatVersion\": 2", StringComparison.Ordinal);

            Assert.Equal(Unsupported, Validator().Validate(record));
        }

        [Theory]
        [InlineData("not a record", "$")]
        [InlineData("{\"format\":\"pc-lot\",\"formatVersion\":1}", "$.format")]
        public void Text_that_is_no_record_is_malformed(string text, string path)
        {
            var check = Assert.IsType<LotCheck.Malformed>(Validator().Check(text));

            Assert.Equal(path, Assert.IsType<ReplayVerdict.Malformed>(check.Verdict).Problems.Single().Path);
        }

        [Fact]
        public void A_record_longer_than_the_cap_is_malformed_without_being_read()
        {
            // The golden win, padded with spaces, which JSON allows: valid at the cap, refused one character past it.
            string win = Golden("six-by-six-win.pc-record.json");
            string atTheCap = win + new string(' ', LotReplayValidator.MaxRecordLength - win.Length);

            Assert.IsType<ReplayVerdict.Valid>(Validator().Validate(atTheCap));
            var refused = Assert.IsType<ReplayVerdict.Malformed>(Validator().Validate(atTheCap + " "));
            Assert.Equal("$: longer than a record may be", refused.Problems.Single().ToString());
        }

        [Fact]
        public void A_malformed_record_keeps_only_its_first_problems()
        {
            // Every empty action has problems of its own: far more than the verdict keeps.
            string actions = string.Join(",", Enumerable.Repeat("{}", 100));
            string record = "{\"format\":\"pc-record\",\"formatVersion\":1,\"actions\":[" + actions + "]}";

            var verdict = Assert.IsType<ReplayVerdict.Malformed>(Validator().Validate(record));

            Assert.Equal(LotReplayValidator.MaxProblems, verdict.Problems.Count);
            Assert.Equal("$.game", verdict.Problems[0].Path);
        }

        [Fact]
        public void Another_games_record_is_malformed_for_this_validator()
        {
            string record = Golden("six-by-six-win.pc-record.json").Replace("\"Jam\"", "\"Sort\"", StringComparison.Ordinal);

            var verdict = Assert.IsType<ReplayVerdict.Malformed>(Validator().Validate(record));

            Assert.Equal("$.game", verdict.Problems.Single().Path);
        }

        private static LotReplayValidator Validator() => new(GoldenSixBySix(), new LotSlotLevels(Plans.Golden));

        private static LotLevel BuiltSlot(int slot) =>
            Assert.IsType<BuildResult.Built>(LotPackBuilder.Build(CampaignJam, new LevelIndex(slot), Plans.Golden)).Level.Level;
    }
}
