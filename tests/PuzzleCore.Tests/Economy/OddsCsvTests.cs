using System;
using System.Linq;
using PuzzleCore.Bot;
using PuzzleCore.Bot.Jam;
using PuzzleCore.Gen;
using PuzzleCore.Records;
using PuzzleCore.Search;
using PuzzleCore.Tests.Support;
using PuzzleEconomy;
using Xunit;

namespace PuzzleCore.Tests.Economy
{
    /// <summary>The odds file: the economy simulator's reader against the engine's writer, the committed files, and every refusal.</summary>
    public sealed class OddsCsvTests
    {
        private const string Header = OddsCsv.Header + "\n";

        private const string TwoLevels =
            Header
            + "1,pack-0000,0,Plan,2,Greedy,200,10,20,30,140,70,100\n"
            + "1,pack-0000,0,Plan,2,Planner3,200,0,50,100,50,40,45\n"
            + "2,pack-0002,2,Think,0,Greedy,200,1,2,3,194,0,194\n"
            + "2,pack-0002,2,Think,0,Planner3,200,200,0,0,0,0,0\n";

        [Fact]
        public void The_reader_takes_the_header_the_engine_writes()
        {
            Assert.Equal(LotOddsCsv.Header, OddsCsv.Header);
        }

        [Fact]
        public void A_file_reads_into_numbered_levels_with_each_bots_runs()
        {
            OddsTable table = Read(TwoLevels);

            Assert.Equal(2, table.Levels.Count);
            Assert.Equal(new[] { "Greedy", "Planner3" }, table.Bots);
            PuzzleEconomy.OddsLevel second = table.Levels[1];
            Assert.Equal((2, "pack-0002", LevelKind.Think, 0), (second.Number.Value, second.Id, second.Kind, second.Slack));
            BotRuns planner3 = table.Levels[0].Of("Planner3").Or(null!);
            Assert.Equal((200, 0, 50, 100, 150, 50, 40, 45), (planner3.Runs, planner3.WonThreeStars, planner3.WonTwoStars, planner3.WonOneStar, planner3.Won, planner3.Fails, planner3.NearMissYes, planner3.RewindWinnable));
            Assert.False(table.Levels[0].Of("Planner1").HasValue);
        }

        [Fact]
        public void What_the_engine_writes_reads_back_count_for_count()
        {
            BotProfile[] profiles = LotOdds.Profiles.ToArray();
            var written = new[]
            {
                new LevelOdds(1, LevelId.Parse("pack-0000").Or(default), new LevelIndex(0), LevelKind.Plan, 2, ReadOnlyArray.CopyOf(profiles.Select((profile, index) =>
                    new ProfileOdds(profile, runs: 200, wonThreeStars: index, wonTwoStars: 10 + index, wonOneStar: 20 + index, nearMissYes: 5, rewindWinnable: 7)))),
                new LevelOdds(2, LevelId.Parse("pack-0003").Or(default), new LevelIndex(3), LevelKind.Think, 0, ReadOnlyArray.CopyOf(profiles.Select(profile =>
                    new ProfileOdds(profile, runs: 200, wonThreeStars: 0, wonTwoStars: 0, wonOneStar: 0, nearMissYes: 200, rewindWinnable: 0)))),
            };

            OddsTable table = Read(LotOddsCsv.Write(written));

            Assert.Equal(new[] { "Greedy", "Planner1", "Planner3" }, table.Bots);
            for (int level = 0; level < written.Length; level++)
            {
                Assert.Equal(written[level].Kind, table.Levels[level].Kind);
                Assert.Equal(written[level].Slack, table.Levels[level].Slack);
                Assert.Equal(written[level].Id.Value, table.Levels[level].Id);
                for (int bot = 0; bot < profiles.Length; bot++)
                {
                    ProfileOdds expected = written[level].Profiles[bot];
                    BotRuns read = table.Levels[level].Bots[bot];
                    Assert.Equal(
                        (expected.Profile.Name, expected.Runs, expected.WonThreeStars, expected.WonTwoStars, expected.WonOneStar, expected.NearMissYes, expected.RewindWinnable),
                        (read.Bot, read.Runs, read.WonThreeStars, read.WonTwoStars, read.WonOneStar, read.NearMissYes, read.RewindWinnable));
                }
            }
        }

        [Theory]
        [InlineData("campaign-jam.odds.csv", 1083, 375)]
        [InlineData("greybox-jam-1-a.odds.csv", 91, 41)]
        [InlineData("greybox-jam-1-b.odds.csv", 91, 41)]
        public void The_committed_odds_files_read_with_every_level_and_three_bots(string file, int levels, int covered)
        {
            OddsTable table = Read(System.IO.File.ReadAllText(RepositoryLayout.FullPath("packs/jam/economy/" + file)));

            Assert.Equal(levels, table.Levels.Count);
            Assert.Equal(covered, table.Levels.Count(level => level.Kind == LevelKind.Think));
            Assert.Equal(new[] { "Greedy", "Planner1", "Planner3" }, table.Bots);
            Assert.All(table.Levels, level => Assert.All(level.Bots, runs => Assert.Equal(200, runs.Runs)));
        }

        [Theory]
        [InlineData("", "file")]
        [InlineData("level,level_id\n1,a\n", "line 1")]
        [InlineData(Header + "1,pack-0000,0,Plan,2,Greedy,200,10,20,30,140,70,100", "file")]
        [InlineData(Header + "1,pack-0000,0,Plan,2,Greedy,200,10,20,30,140,70\n", "line 2")]
        [InlineData(Header + "1,pack-0000,0,Plan,2,Greedy,200,010,20,30,140,70,100\n", "line 2")]
        [InlineData(Header + "1,pack-0000,0,Plan,-2,Greedy,200,10,20,30,140,70,100\n", "line 2")]
        [InlineData(Header + "1,pack-0000,0,Easy,2,Greedy,200,10,20,30,140,70,100\n", "line 2")]
        [InlineData(Header + "1,pack-0000,0,Plan,2,,200,10,20,30,140,70,100\n", "line 2")]
        [InlineData(Header + "0,pack-0000,0,Plan,2,Greedy,200,10,20,30,140,70,100\n", "line 2")]
        [InlineData(Header + "1,pack-0000,0,Plan,2,Greedy,200,10,20,30,141,70,100\n", "line 2")]
        [InlineData(Header + "1,pack-0000,0,Plan,2,Greedy,200,100,100,30,0,0,0\n", "line 2")]
        [InlineData(Header + "1,pack-0000,0,Plan,2,Greedy,200,10,20,30,140,141,100\n", "line 2")]
        [InlineData(Header + "2,pack-0001,1,Plan,2,Greedy,200,10,20,30,140,70,100\n", "level 2")]
        [InlineData(Header + "1,pack-0000,0,Plan,2,Greedy,200,10,20,30,140,70,100\n2,pack-0001,1,Plan,2,Greedy,200,10,20,30,140,70,100\n1,pack-0000,0,Plan,2,Planner3,200,10,20,30,140,70,100\n", "level 1")]
        [InlineData(Header + "1,pack-0000,0,Plan,2,Greedy,200,10,20,30,140,70,100\n1,pack-0000,0,Think,2,Planner3,200,10,20,30,140,70,100\n", "level 1")]
        [InlineData(Header + "1,pack-0000,0,Plan,2,Greedy,200,10,20,30,140,70,100\n2,pack-0001,1,Plan,2,Planner3,200,10,20,30,140,70,100\n", "file")]
        [InlineData(Header + "1,x,0,Plan,0,Greedy,999999999,999999999,999999999,999999999,0,0,0\n", "line 2")]
        [InlineData(Header + "1,pack-0000,0,Plan,2,Greedy,200,10,20,30,140,70,100\n1,pack-0000,0,Plan,2,Greedy,200,10,20,30,140,70,100\n", "level 1")]
        [InlineData(Header + "1,pack-0000,0,Plan,2,Greedy,200,10,20,30,140,70,100\n1,pack-0000,1,Plan,2,Planner3,200,10,20,30,140,70,100\n", "level 1")]
        public void A_file_out_of_its_shape_is_refused_where_the_problem_lies(string text, string where)
        {
            OddsReadResult.Invalid invalid = Assert.IsType<OddsReadResult.Invalid>(OddsCsv.Read(text));

            Assert.Equal(where, invalid.Problems[0].Path);
        }

        [Fact]
        public void An_odds_table_names_each_bot_once_a_level()
        {
            var greedy = new BotRuns("Greedy", runs: 200, wonThreeStars: 200, wonTwoStars: 0, wonOneStar: 0, nearMissYes: 0, rewindWinnable: 0);
            var level = new PuzzleEconomy.OddsLevel(new PuzzleEconomy.LevelNumber(1), "pack-0000", LevelKind.Plan, 0, ReadOnlyArray.Of(greedy, greedy));

            Assert.Throws<ArgumentException>(() => new OddsTable(ReadOnlyArray.Of(level)));
        }

        private static OddsTable Read(string text) =>
            OddsCsv.Read(text) is OddsReadResult.Read read ? read.Table : throw new InvalidOperationException("The odds do not read.");
    }
}
