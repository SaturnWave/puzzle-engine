using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using PuzzleCore.Gen;
using PuzzleCore.Jam;
using PuzzleCore.Packs;
using PuzzleCore.Play;
using PuzzleCore.Randomness;
using PuzzleCore.Records;
using PuzzleCore.Search;
using PuzzleCore.Tests.Support;
using Xunit;
using static PuzzleCore.Tests.Validation.ValidationRecords;

namespace PuzzleCore.Tests.Validation
{
    /// <summary>
    /// The validate command as a user runs it (P6, TC13): a line per record with its verdict, how a valid one ended and
    /// whether its final position could still be won. Exit code 0 when every record is valid, 1 when one is refused, 2 for
    /// a file that cannot be read, a malformed record or no record at all.
    /// </summary>
    public sealed class ValidateCommandTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "puzzle-validate-cli-" + Guid.NewGuid().ToString("N"));

        public ValidateCommandTests() => Directory.CreateDirectory(_folder);

        public void Dispose() => Directory.Delete(_folder, recursive: true);

        [Fact]
        public void Validate_without_a_record_exits_2_with_the_usage()
        {
            CliResult result = CliProcess.Run("validate");

            Assert.Equal(2, result.ExitCode);
            Assert.Contains("PuzzleCore.Cli validate [--pack <pack.json>]... <record.json>...", result.Output, StringComparison.Ordinal);
        }

        [Fact]
        public void A_record_of_a_given_pack_s_level_is_found()
        {
            PackId goldenGen = PackId.Parse("golden-gen").Or(default);
            string pack = SavedPack("golden-gen.pack.json", LotPackWriter.Build(goldenGen, Plans.Golden, 1));
            string record = Saved("golden-gen-0", RecordOfBuiltSlot(goldenGen, 0));

            CliResult result = CliProcess.Run("validate", "--pack", pack, record);

            Assert.Equal((0, record + ": Valid, still in play (retry or quit), moves 0, final position winnable\nvalid 1/1\n"), (result.ExitCode, result.Output));
        }

        [Fact]
        public void A_given_pack_comes_before_the_embedded_one_of_its_id()
        {
            // A campaign-jam pack whose slot 0 is another level than the embedded pack's: the level that shape would give is refused.
            LotLevel embedded = CommittedCampaign.Level(0);
            GradedLotPack other = LotPackWriter.Build(CampaignJam, Plans.Golden, 1, NoveltyWindow.Empty.With(LotShape.Of(embedded)));
            string pack = SavedPack("other-campaign.pack.json", other);
            string record = Saved("other-slot-0", Write(CampaignJam, "campaign-jam-0000", other.Levels[0].Built.Level, PlayMode.Campaign));

            CliResult given = CliProcess.Run("validate", "--pack", pack, record);
            CliResult alone = CliProcess.Run("validate", record);

            Assert.Equal(0, given.ExitCode);
            Assert.Equal((1, record + ": UnknownLevel\nvalid 0/1\n"), (alone.ExitCode, alone.Output));
        }

        [Theory]
        [InlineData("missing", null, "cannot read: ")]
        [InlineData("empty-object", "{}", "not a pack: $.format")]
        [InlineData("later-format", "{\"format\":\"pc-pack\",\"formatVersion\":2}", "unsupported pack format version")]
        [InlineData(
            "sort-pack",
            "{\"format\":\"pc-pack\",\"formatVersion\":1,\"game\":\"Sort\",\"packId\":\"x\",\"packVersion\":1,\"rulesVersion\":1,\"generatorVersion\":1,\"levels\":[],\"retired\":[]}",
            "a pack this engine cannot play: NotAJamPack")]
        public void A_pack_that_cannot_be_used_exits_2_before_any_record(string name, string? text, string why)
        {
            string pack = Path.Combine(_folder, name + ".pack.json");
            if (text is not null)
            {
                File.WriteAllText(pack, text);
            }

            CliResult result = CliProcess.Run("validate", "--pack", pack, GoldenPath("six-by-six-win.pc-record.json"));

            Assert.Equal(2, result.ExitCode);
            Assert.StartsWith(pack + ": " + why, result.Output, StringComparison.Ordinal);
            Assert.DoesNotContain("valid ", result.Output, StringComparison.Ordinal);
        }

        [Fact]
        public void A_pack_with_a_level_the_engine_refuses_names_that_level()
        {
            // The golden board under pack x, its pillar listed twice: readable, but not the canonical text.
            PackId packId = PackId.Parse("x").Or(default);
            string text = LotText.Write(SixBySixBoard()).Replace("pillars=4", "pillars=4,4", StringComparison.Ordinal);
            var level = new PackLevel(LevelId.For(packId, new LevelIndex(0)).Or(default), new LevelIndex(0), LevelFingerprint.OfText(text), text);
            var file = new PackFile(
                GameKind.Jam, packId, PackVersion.First, LotText.RulesVersion, new GeneratorVersion(1),
                levels: ReadOnlyArray.Of(level), retired: ReadOnlyArray.Empty<PackLevel>());
            string pack = Path.Combine(_folder, "x.pack.json");
            File.WriteAllText(pack, PackJson.Write(file));

            CliResult result = CliProcess.Run("validate", "--pack", pack, GoldenPath("six-by-six-win.pc-record.json"));

            Assert.Equal((2, pack + ": a pack this engine cannot play: TextNotCanonical at x-0000\n"), (result.ExitCode, result.Output));
        }

        [Fact]
        public void A_record_of_a_board_that_a_given_pack_has_replaced_since_is_judged()
        {
            // Pack x in its second version: where the first one had the golden board, the campaign's first level stands now.
            PackId packId = PackId.Parse("x").Or(default);
            PackLevel At0(string text) => new(LevelId.For(packId, new LevelIndex(0)).Or(default), new LevelIndex(0), LevelFingerprint.OfText(text), text);
            var file = new PackFile(
                GameKind.Jam, packId, new PackVersion(2), LotText.RulesVersion, new GeneratorVersion(1),
                levels: ReadOnlyArray.Of(At0(LotText.Write(CommittedCampaign.Pack.Levels[0].Lot))),
                retired: ReadOnlyArray.Of(At0(LotText.Write(SixBySixBoard()))));
            string pack = Path.Combine(_folder, "x.pack.json");
            File.WriteAllText(pack, PackJson.Write(file));
            string record = Saved("replaced", Golden("six-by-six-win.pc-record.json")
                .Replace("\"golden-jam\"", "\"x\"", StringComparison.Ordinal)
                .Replace("\"six-by-six\"", "\"x-0000\"", StringComparison.Ordinal));

            CliResult result = CliProcess.Run("validate", "--pack", pack, record);

            Assert.Equal((0, record + ": Valid, won, moves 9\nvalid 1/1\n"), (result.ExitCode, result.Output));
        }

        [Fact]
        public void Two_given_packs_of_one_id_exit_2()
        {
            string pack = SavedPack("golden-gen.pack.json", LotPackWriter.Build(PackId.Parse("golden-gen").Or(default), Plans.Golden, 1));

            CliResult result = CliProcess.Run("validate", "--pack", pack, "--pack", pack, GoldenPath("six-by-six-win.pc-record.json"));

            Assert.Equal((2, pack + ": a second pack with the id golden-gen\n"), (result.ExitCode, result.Output));
        }

        [Theory]
        [InlineData(false)] // --pack without its file
        [InlineData(true)] // a pack and no record
        public void Validate_without_a_record_after_its_packs_prints_its_usage(bool withPack)
        {
            string[] arguments = withPack
                ? new[] { "validate", "--pack", SavedPack("golden-gen.pack.json", LotPackWriter.Build(PackId.Parse("golden-gen").Or(default), Plans.Golden, 1)) }
                : new[] { "validate", "--pack" };

            CliResult result = CliProcess.Run(arguments);

            Assert.Equal((2, "usage: validate [--pack <pack.json>]... <record.json>...\n"), (result.ExitCode, result.Output));
        }

        [Fact]
        public void Each_golden_record_is_judged_on_its_own_line()
        {
            string win = GoldenPath("six-by-six-win.pc-record.json");
            string rescue = GoldenPath("six-by-six-rescue.pc-record.json");
            string acrossReveal = GoldenPath("six-by-six-rewind-across-reveal.pc-record.json");

            CliResult result = CliProcess.Run("validate", win, rescue, acrossReveal);

            Assert.Equal(
                (1, win + ": Valid, won, moves 9\n"
                    + rescue + ": Valid, won, moves 9\n"
                    + acrossReveal + ": Invalid at action 4: RewindOutOfRange\n"
                    + "valid 2/3\n"),
                (result.ExitCode, result.Output));
        }

        [Fact]
        public void A_valid_record_says_how_it_ended_and_whether_its_position_could_still_be_won()
        {
            // On the 6×6 board, 1 then 8 leaves a game still in play that can no longer be won; 0, 3, 1, 8 fills the bays,
            // and one spare bay can still win from there.
            string conceded = Record("conceded", Move(0), Concede());
            string leftWinnable = Record("left-winnable", Move(0), Move(3));
            string leftLost = Record("left-lost", Move(1), Move(8));
            string failed = Record("failed", Move(0), Move(3), Move(1), Move(8));
            string spared = Record("spared", Move(0), Move(3), Move(1), Move(8), TakeSpare());
            string concededAfterFail = Record("conceded-after-fail", Move(0), Move(3), Move(1), Move(8), Concede());
            string rescued = Record("rescued", RescuedByTheSpare());

            CliResult result = CliProcess.Run("validate", conceded, leftWinnable, leftLost, failed, spared, concededAfterFail, rescued);

            Assert.Equal(
                (0, conceded + ": Valid, conceded, moves 1, final position winnable\n"
                    + leftWinnable + ": Valid, still in play (retry or quit), moves 2, final position winnable\n"
                    + leftLost + ": Valid, still in play (retry or quit), moves 2, final position not winnable\n"
                    + failed + ": Valid, failed (SlotsFull), moves 4, final position not winnable\n"
                    + spared + ": Valid, still in play (retry or quit), moves 4, spare used, final position winnable\n"
                    + concededAfterFail + ": Valid, conceded, moves 4, final position not winnable\n"
                    + rescued + ": Valid, won, moves 9, spare used\n"
                    + "valid 7/7\n"),
                (result.ExitCode, result.Output));
        }

        [Fact]
        public void A_record_of_a_campaign_pack_level_is_found()
        {
            // The embedded campaign pack's first covered level, won along a path the solver finds.
            PackedLot covered = CommittedCampaign.Pack.Levels.First(level => level.Lot.IsCoveredLevel);
            var solved = Assert.IsType<SolveResult<Exit>.Solved>(LotSolver.SolveFrom(covered.Lot, LotState.Start(covered.Lot), new NodeBudget(1_000_000)));
            string record = Saved(
                "first-covered",
                Write(CampaignJam, covered.Level.Value, covered.Lot, PlayMode.Campaign, solved.Path.Select(exit => Move(exit.Piece.Value)).ToArray()));

            CliResult result = CliProcess.Run("validate", record);

            Assert.Equal((0, record + ": Valid, won, moves " + solved.Path.Count + "\nvalid 1/1\n"), (result.ExitCode, result.Output));
        }

        [Fact]
        public void A_level_outside_the_embedded_packs_is_unknown_even_though_it_could_be_built()
        {
            // The slot after the campaign's last is in no pack (a golden-plan level is built for it), and golden-gen is no embedded pack.
            PackId goldenGen = PackId.Parse("golden-gen").Or(default);
            string past = Saved("past", RecordOfBuiltSlot(CampaignJam, Plans.CampaignLength));
            string otherPack = Saved("other-pack", RecordOfBuiltSlot(goldenGen, 0));

            CliResult result = CliProcess.Run("validate", past, otherPack);

            Assert.Equal((1, past + ": UnknownLevel\n" + otherPack + ": UnknownLevel\nvalid 0/2\n"), (result.ExitCode, result.Output));
        }

        [Fact]
        public void A_refused_record_exits_1()
        {
            string unknown = Saved("unknown", Golden("six-by-six-win.pc-record.json").Replace("\"six-by-six\"", "\"seven-by-seven\"", StringComparison.Ordinal));
            string unsupported = Saved("unsupported", Golden("six-by-six-win.pc-record.json").Replace("\"rulesVersion\": 1,", "\"rulesVersion\": 2,", StringComparison.Ordinal));

            CliResult result = CliProcess.Run("validate", unknown, unsupported);

            Assert.Equal(
                (1, unknown + ": UnknownLevel\n" + unsupported + ": UnsupportedVersion\nvalid 0/2\n"),
                (result.ExitCode, result.Output));
        }

        [Theory]
        [InlineData("missing", null)]
        [InlineData("malformed", "{}")]
        public void A_file_that_cannot_be_read_or_a_malformed_record_exits_2(string name, string? text)
        {
            string path = text is null ? Path.Combine(_folder, name + ".pc-record.json") : Saved(name, text);

            CliResult result = CliProcess.Run("validate", path);

            Assert.Equal(2, result.ExitCode);
            Assert.EndsWith("valid 0/1\n", result.Output, StringComparison.Ordinal);
        }

        [Theory]
        [InlineData("unknown", "malformed")]
        [InlineData("malformed", "unknown")]
        public void A_worse_record_sets_the_exit_code_in_either_order(string first, string second)
        {
            string SavedRecordOf(string kind) => kind == "unknown"
                ? Saved(kind, Golden("six-by-six-win.pc-record.json").Replace("\"six-by-six\"", "\"seven-by-seven\"", StringComparison.Ordinal))
                : Saved(kind, "{}");

            CliResult result = CliProcess.Run("validate", SavedRecordOf(first), SavedRecordOf(second));

            Assert.Equal(2, result.ExitCode);
        }

        [Theory]
        [InlineData("")] // no path at all
        [InlineData("folder")] // a folder, not a file
        public void A_path_that_cannot_be_read_leaves_the_next_records_to_be_judged(string kind)
        {
            string unreadable = kind == "folder" ? _folder : kind;
            string valid = GoldenPath("six-by-six-win.pc-record.json");

            CliResult result = CliProcess.Run("validate", unreadable, valid);
            string[] lines = result.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries);

            Assert.Equal(2, result.ExitCode);
            Assert.StartsWith(unreadable + ": cannot read: ", lines[0], StringComparison.Ordinal);
            Assert.Equal(valid + ": Valid, won, moves 9", lines[1]);
        }

        [Fact]
        public void A_byte_order_mark_is_part_of_the_record_as_a_server_would_get_it()
        {
            string marked = Path.Combine(_folder, "marked.pc-record.json");
            File.WriteAllText(marked, Golden("six-by-six-win.pc-record.json"), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

            CliResult result = CliProcess.Run("validate", marked);

            Assert.Equal((2, marked + ": Malformed: $: not valid JSON\nvalid 0/1\n"), (result.ExitCode, result.Output));
        }

        [Fact]
        public void The_exit_code_is_the_worst_of_the_records()
        {
            string malformed = Saved("malformed", Golden("six-by-six-win.pc-record.json").Replace("\"Jam\"", "\"Sort\"", StringComparison.Ordinal));
            string missing = Path.Combine(_folder, "missing.pc-record.json");
            string valid = GoldenPath("six-by-six-win.pc-record.json");

            CliResult result = CliProcess.Run("validate", malformed, missing, valid);
            string[] lines = result.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries);

            Assert.Equal(2, result.ExitCode);
            Assert.Equal(4, lines.Length);
            Assert.Equal(malformed + ": Malformed: $.game: expected \"Jam\"", lines[0]);
            Assert.StartsWith(missing + ": cannot read: ", lines[1], StringComparison.Ordinal);
            Assert.Equal(valid + ": Valid, won, moves 9", lines[2]);
            Assert.Equal("valid 1/3", lines[3]);
        }

        /// <summary>The fail of 0, 3, 1, 8, the spare, then the solver's win from there.</summary>
        private static RecordAction<Exit>[] RescuedByTheSpare()
        {
            var rules = new JamRules(SixBySixBoard());
            var attempt = new Attempt<LotState, Exit, ExitRejection>(rules, rules.Start, PlayMode.Campaign);
            foreach (int piece in new[] { 0, 3, 1, 8 })
            {
                Assert.IsType<StepResult<ExitRejection>.Done>(attempt.Move(new Exit(new PieceId((byte)piece))));
            }

            Assert.IsType<StepResult<ExitRejection>.Done>(attempt.TakeSpare());
            var solved = Assert.IsType<SolveResult<Exit>.Solved>(LotSolver.SolveFrom(rules.Level, attempt.Current, new NodeBudget(1_000_000)));
            return new[] { Move(0), Move(3), Move(1), Move(8), TakeSpare() }
                .Concat(solved.Path.Select(exit => Move(exit.Piece.Value)))
                .ToArray();
        }

        /// <summary>A record with no actions of a slot the builder can build.</summary>
        private static string RecordOfBuiltSlot(PackId pack, int slot)
        {
            LotLevel level = Assert.IsType<BuildResult.Built>(LotPackBuilder.Build(pack, new LevelIndex(slot), Plans.Golden)).Level.Level;
            return Write(pack, pack.Value + "-" + slot.ToString("0000", CultureInfo.InvariantCulture), level, PlayMode.Campaign);
        }

        /// <summary>A record of the golden 6×6 board with these actions, saved in the test's folder; returns its path.</summary>
        private string Record(string name, params RecordAction<Exit>[] actions) =>
            Saved(name, Write(PackId.Parse("golden-jam").Or(default), "six-by-six", SixBySixBoard(), PlayMode.Campaign, actions));

        /// <summary>A pack the writer built, saved as gen writes it; returns its path.</summary>
        private string SavedPack(string file, GradedLotPack pack)
        {
            string path = Path.Combine(_folder, file);
            File.WriteAllText(path, PackJson.Write(LotPackWriter.ContainerOf(pack)));
            return path;
        }

        private string Saved(string name, string text)
        {
            string path = Path.Combine(_folder, name + ".pc-record.json");
            File.WriteAllText(path, text);
            return path;
        }
    }
}
