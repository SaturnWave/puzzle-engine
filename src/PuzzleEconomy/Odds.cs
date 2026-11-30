using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PuzzleCore;
using PuzzleCore.Json;
using PuzzleCore.Records;
using PuzzleCore.Search;

namespace PuzzleEconomy
{
    /// <summary>
    /// A bot's runs on one level as an odds file counts them (written by the engine's odds command): the wins by their stars,
    /// and of the fails those with a near miss of Yes and those with a winnable rewind. Build it with named arguments.
    /// </summary>
    public sealed record BotRuns
    {
        public BotRuns(string bot, int runs, int wonThreeStars, int wonTwoStars, int wonOneStar, int nearMissYes, int rewindWinnable)
        {
            // Summed as long: counts too large for an int are counts that do not fit, never an overflow.
            long won = (long)wonThreeStars + wonTwoStars + wonOneStar;
            bool countsFit = runs > 0 && wonThreeStars >= 0 && wonTwoStars >= 0 && wonOneStar >= 0 && won <= runs;
            long fails = runs - won;
            bool failCountsFit = nearMissYes >= 0 && nearMissYes <= fails && rewindWinnable >= 0 && rewindWinnable <= fails;
            if (!countsFit || !failCountsFit)
            {
                throw new ArgumentException("The wins are counts of the runs, and the near misses and winnable rewinds counts of the fails.", nameof(runs));
            }

            Bot = bot;
            Runs = runs;
            WonThreeStars = wonThreeStars;
            WonTwoStars = wonTwoStars;
            WonOneStar = wonOneStar;
            NearMissYes = nearMissYes;
            RewindWinnable = rewindWinnable;
        }

        public string Bot { get; }

        public int Runs { get; }

        public int WonThreeStars { get; }

        public int WonTwoStars { get; }

        public int WonOneStar { get; }

        public int NearMissYes { get; }

        public int RewindWinnable { get; }

        public int Won => WonThreeStars + WonTwoStars + WonOneStar;

        public int Fails => Runs - Won;
    }

    /// <summary>One level of an odds file: the player's level number, its id, kind and slack, and each bot's runs, in the file's order.</summary>
    public sealed record OddsLevel(LevelNumber Number, string Id, LevelKind Kind, int Slack, ReadOnlyArray<BotRuns> Bots)
    {
        /// <summary>The named bot's runs on this level, or None when the file has none.</summary>
        public Option<BotRuns> Of(string bot)
        {
            foreach (BotRuns runs in Bots)
            {
                if (string.Equals(runs.Bot, bot, StringComparison.Ordinal))
                {
                    return Option.Some(runs);
                }
            }

            return Option.None<BotRuns>();
        }
    }

    /// <summary>A pack's levels with the bots' odds, numbered 1, 2, ... in play order, every level with the same bots in the same order, each once.</summary>
    public sealed class OddsTable
    {
        public OddsTable(ReadOnlyArray<OddsLevel> levels)
        {
            if (levels.Count == 0)
            {
                throw new ArgumentException("An odds table holds at least one level.", nameof(levels));
            }

            ReadOnlyArray<string> bots = ReadOnlyArray.CopyOf(levels[0].Bots.Select(runs => runs.Bot));
            if (bots.Distinct(StringComparer.Ordinal).Count() != bots.Count)
            {
                throw new ArgumentException("An odds table's level names each bot once.", nameof(levels));
            }

            for (int index = 0; index < levels.Count; index++)
            {
                if (levels[index].Number.Value != index + 1)
                {
                    throw new ArgumentException("An odds table's levels are numbered 1, 2, ... in order.", nameof(levels));
                }

                if (!levels[index].Bots.Select(runs => runs.Bot).SequenceEqual(bots, StringComparer.Ordinal))
                {
                    throw new ArgumentException("Every level of an odds table has the same bots in the same order.", nameof(levels));
                }
            }

            Levels = levels;
            Bots = bots;
        }

        public ReadOnlyArray<OddsLevel> Levels { get; }

        /// <summary>The bots every level has runs of, in the file's order.</summary>
        public ReadOnlyArray<string> Bots { get; }

        public bool Has(string bot) => Bots.Contains(bot, StringComparer.Ordinal);
    }

    /// <summary>What reading an odds file gave: the table, or every problem found, each with its line. Closed set.</summary>
    public abstract record OddsReadResult
    {
        private OddsReadResult()
        {
        }

        public sealed record Read(OddsTable Table) : OddsReadResult;

        public sealed record Invalid(ReadOnlyArray<FileProblem> Problems) : OddsReadResult;
    }

    /// <summary>
    /// Reads an odds file ({packId}.odds.csv, the engine's odds command) strictly: the exact header, then one row per level and
    /// bot of thirteen fields, '\n' line ends with one after the last row; plain decimal numbers; a level's rows together,
    /// agreeing on its id, slot, kind and slack and naming each bot once, and the levels numbered 1, 2, ... A problem is
    /// reported with its line ("line 7") or level ("level 3"); the reader never throws.
    /// </summary>
    public static class OddsCsv
    {
        public const string Header =
            "level,level_id,slot,kind,slack,profile,runs,won_three_stars,won_two_stars,won_one_star,fails,near_miss_yes,rewind_winnable";

        private const int Fields = 13;
        private const int MaxProblems = 20;

        // The fields that hold numbers: level, slot, slack, runs, the three win counts, fails, near_miss_yes, rewind_winnable.
        private static readonly int[] NumberFields = { 0, 2, 4, 6, 7, 8, 9, 10, 11, 12 };

        public static OddsReadResult Read(string text)
        {
            string[] lines = text.Split('\n');
            if (lines.Length < 3 || lines[lines.Length - 1].Length != 0)
            {
                return Invalid(new FileProblem("file", "expected the header, at least one row, and a line end after the last row"));
            }

            if (!string.Equals(lines[0], Header, StringComparison.Ordinal))
            {
                return Invalid(new FileProblem("line 1", "expected the odds header " + Header));
            }

            var problems = new List<FileProblem>();
            var rows = new List<OddsRow>();
            for (int index = 1; index < lines.Length - 1 && problems.Count < MaxProblems; index++)
            {
                if (RowOf(lines[index], LineName(index), problems).TryGet(out OddsRow? row))
                {
                    rows.Add(row);
                }
            }

            return problems.Count > 0 ? Invalid(problems.ToArray()) : TableOf(rows);
        }

        /// <summary>The rows gathered into levels: a level's rows come together, agree on its id, slot, kind and slack, name each bot once, and the levels count up from 1.</summary>
        private static OddsReadResult TableOf(List<OddsRow> rows)
        {
            var levels = new List<OddsLevel>();
            int start = 0;
            while (start < rows.Count)
            {
                OddsRow first = rows[start];
                int end = start;
                while (end < rows.Count && rows[end].Number == first.Number)
                {
                    end++;
                }

                List<OddsRow> level = rows.GetRange(start, end - start);
                bool agrees = level.All(row =>
                    string.Equals(row.Id, first.Id, StringComparison.Ordinal) && row.Slot == first.Slot && row.Kind == first.Kind && row.Slack == first.Slack);
                bool eachBotOnce = level.Select(row => row.Runs.Bot).Distinct(StringComparer.Ordinal).Count() == level.Count;
                if (!agrees || !eachBotOnce || first.Number != levels.Count + 1)
                {
                    return Invalid(new FileProblem(
                        "level " + first.Number.ToString(CultureInfo.InvariantCulture),
                        "a level's rows come together, agree on its id, slot, kind and slack, and name each bot once, and the levels are numbered 1, 2, ..."));
                }

                levels.Add(new OddsLevel(new LevelNumber(first.Number), first.Id, first.Kind, first.Slack, ReadOnlyArray.CopyOf(level.Select(row => row.Runs))));
                start = end;
            }

            try
            {
                return new OddsReadResult.Read(new OddsTable(ReadOnlyArray.CopyOf(levels)));
            }
            catch (ArgumentException problem)
            {
                return Invalid(new FileProblem("file", problem.Message));
            }
        }

        private static Option<OddsRow> RowOf(string line, string where, List<FileProblem> problems)
        {
            string[] fields = line.Split(',');
            if (fields.Length != Fields)
            {
                problems.Add(new FileProblem(where, "expected 13 fields"));
                return Option.None<OddsRow>();
            }

            var numbers = new int[Fields];
            foreach (int field in NumberFields)
            {
                if (!IsPlainNumber(fields[field]) || !int.TryParse(fields[field], NumberStyles.None, CultureInfo.InvariantCulture, out numbers[field]))
                {
                    problems.Add(new FileProblem(where, "field " + (field + 1).ToString(CultureInfo.InvariantCulture) + " is not a plain number"));
                    return Option.None<OddsRow>();
                }
            }

            if (!ContractNames.KindNamed(fields[3]).TryGet(out LevelKind kind) || fields[1].Length == 0 || fields[5].Length == 0 || numbers[0] < 1)
            {
                problems.Add(new FileProblem(where, "expected a level from 1, a level id, a kind (Plan or Think) and a bot"));
                return Option.None<OddsRow>();
            }

            BotRuns runs;
            try
            {
                runs = new BotRuns(
                    fields[5],
                    runs: numbers[6],
                    wonThreeStars: numbers[7],
                    wonTwoStars: numbers[8],
                    wonOneStar: numbers[9],
                    nearMissYes: numbers[11],
                    rewindWinnable: numbers[12]);
            }
            catch (ArgumentException problem)
            {
                problems.Add(new FileProblem(where, problem.Message));
                return Option.None<OddsRow>();
            }

            if (runs.Fails != numbers[10])
            {
                problems.Add(new FileProblem(where, "the fails are not the runs less the wins"));
                return Option.None<OddsRow>();
            }

            return Option.Some(new OddsRow(numbers[0], fields[1], numbers[2], kind, numbers[4], runs));
        }

        /// <summary>Digits only, at most nine, with no leading zero (zero itself is "0").</summary>
        private static bool IsPlainNumber(string text) =>
            text.Length > 0 && text.Length <= 9 && text.All(character => character >= '0' && character <= '9') && (text.Length == 1 || text[0] != '0');

        /// <summary>The name of a line by its index in the file: "line 1" is the header.</summary>
        private static string LineName(int index) => "line " + (index + 1).ToString(CultureInfo.InvariantCulture);

        private static OddsReadResult Invalid(params FileProblem[] problems) => new OddsReadResult.Invalid(ReadOnlyArray.CopyOf(problems));

        /// <summary>One row of the file: a level's number, id, slot, kind and slack, and one bot's runs on it.</summary>
        private sealed record OddsRow(int Number, string Id, int Slot, LevelKind Kind, int Slack, BotRuns Runs);
    }
}
