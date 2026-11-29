using System.Collections.Generic;
using System.Globalization;
using System.IO;
using PuzzleCore;
using PuzzleCore.Jam;
using PuzzleCore.Packs;
using PuzzleCore.Records;
using PuzzleCore.Search;

namespace CoveredLot.Playtest.Game
{
    /// <summary>One playable level: its name, the loaded level and its par (fewest bays that win).</summary>
    public sealed record PlaytestLevel(string Name, LotLevel Level, CapacityCount PeakPar);

    /// <summary>
    /// The playtest catalogue: the brief's covered 6×6 example board, then the first levels of the campaign pack as the
    /// engine repository holds it (packs/jam/campaign-jam.pack.json, embedded at build time), so the playtest plays what
    /// the game ships. Since P10 the campaign comes from its content plan with bot gates, which only PuzzleCore.Gen can
    /// play, so the playtest loads the written pack instead of building one. Built once and shared; levels are immutable.
    /// </summary>
    public sealed class PlaytestLevels
    {
        public const int CampaignLevels = 80;

        private const string CampaignResource = "CoveredLot.Playtest.packs.campaign-jam.pack.json";

        private const string ExampleBoard =
            "pc-lot\nr=1\nsize=6x6\nbays=4\npillars=4\n"
            + "vehicles=B:1:2:N;R:8:2:E;Y:12:2:E;B:14:2:S;B:16:2:E;Y:23:2:N;R:24:2:N;R:27:2:W;Y:33:2:E\n"
            + "covers=3,7\nclues=Not(3,R)";

        private static readonly NodeBudget ParBudget = new NodeBudget(1_000_000);

        public PlaytestLevels()
        {
            var levels = new List<PlaytestLevel>();
            if (LotText.Read(ExampleBoard) is LotTextResult.Read read
                && LotLoader.Load(read.Definition) is LoadResult.Loaded example
                && LotSolver.PeakPar(example.Level, example.Level.Bays.AsCapacity, ParBudget) is PeakParResult.Found examplePar)
            {
                levels.Add(new PlaytestLevel("Example 6×6 (covered)", example.Level, examplePar.Peak));
            }

            int number = 0;
            foreach (PackedLot packed in CampaignPack().Levels)
            {
                number++;
                if (number > CampaignLevels)
                {
                    break;
                }

                if (LotSolver.PeakPar(packed.Lot, packed.Lot.Bays.AsCapacity, ParBudget) is PeakParResult.Found par)
                {
                    levels.Add(new PlaytestLevel(NameOf(number, packed.Lot), packed.Lot, par.Peak));
                }
            }

            All = levels;
        }

        public IReadOnlyList<PlaytestLevel> All { get; }

        /// <summary>"Level 12 · 8x8", with " · covered D2" on a covered level: its number is its place in the pack, from 1.</summary>
        private static string NameOf(int number, LotLevel level)
        {
            string name = "Level " + number.ToString(CultureInfo.InvariantCulture) + " · " + level.Size.ToString();
            return level.CoveredAtStartMask != 0 && new LotClues(level).Grade(ParBudget) is DeductionGrade.Graded grade
                ? name + " · covered " + ContractNames.Of(grade.Rung)
                : name;
        }

        private static LotPack CampaignPack()
        {
            using Stream stream = typeof(PlaytestLevels).Assembly.GetManifestResourceStream(CampaignResource)
                ?? throw new InvalidOperationException(CampaignResource + " is not embedded in the playtest.");
            using var reader = new StreamReader(stream);
            if (!(PackJson.Read(reader.ReadToEnd()) is PackReadResult.Read file) || !(LotPackLoader.Load(file.File) is LotPackLoadResult.Loaded loaded))
            {
                throw new InvalidOperationException("The embedded campaign pack does not load.");
            }

            return loaded.Pack;
        }
    }
}
