using System.IO;
using PuzzleCore.Jam;
using PuzzleCore.Randomness;
using PuzzleCore.Records;
using PuzzleCore.Tests.Jam;
using PuzzleCore.Tests.Support;
using PuzzleCore.Validation;
using Xunit;

namespace PuzzleCore.Tests.Validation
{
    /// <summary>The golden 6×6 board and records, and records written for any level, for the validation tests.</summary>
    internal static class ValidationRecords
    {
        public static readonly PackId CampaignJam = PackId.Parse("campaign-jam").Or(default);

        public static string GoldenPath(string file) => RepositoryLayout.FullPath("packs/jam/golden/" + file);

        public static string Golden(string file) => File.ReadAllText(GoldenPath(file));

        /// <summary>The golden board under the ids its golden records name.</summary>
        public static HandMadeLotLevels GoldenSixBySix() => new(new HandMadeLotLevel(
            PackId.Parse("golden-jam").Or(default), LevelId.Parse("six-by-six").Or(default), SixBySixBoard()));

        public static LotLevel SixBySixBoard() =>
            Boards.Load(Assert.IsType<LotTextResult.Read>(LotText.Read(Golden("six-by-six.pc-lot"))).Definition);

        /// <summary>The board as a record of it names it.</summary>
        public static LevelRef NameOf(PackId pack, LevelId id, LotLevel board) => new(pack, id, LevelFingerprint.OfText(LotText.Write(board)));

        public static string Write(PackId pack, string levelId, LotLevel level, PlayMode mode, params RecordAction<Exit>[] actions) =>
            RecordJson.Write(
                new ActionRecord<Exit>(
                    GameKind.Jam,
                    mode,
                    NameOf(pack, LevelId.Parse(levelId).Or(default), level),
                    LotText.RulesVersion,
                    ReadOnlyArray.CopyOf(actions)),
                ExitJson.Instance);

        public static RecordAction<Exit> Move(int piece) => new RecordAction<Exit>.Move(new Exit(new PieceId((byte)piece)), new ElapsedMs(0));

        public static RecordAction<Exit> TakeSpare() => new RecordAction<Exit>.TakeSpare(new ElapsedMs(0));

        public static RecordAction<Exit> Concede() => new RecordAction<Exit>.Concede(new ElapsedMs(0));
    }
}
