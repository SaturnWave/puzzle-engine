using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using PuzzleCore.Bot;
using PuzzleCore.Jam;
using PuzzleCore.Records;

namespace PuzzleCore.Gen
{
    /// <summary>
    /// The files bench writes (P9): {packId}.bench.csv, one row per measured check, and each fail position as a Campaign
    /// record {levelId}.{profile}-{run:000}.pc-record.json (the profile's name in lower case) beside its level's text
    /// {levelId}.pc-lot, so "replay" reproduces it and the greybox's timing log on the reference phone (P13) can replay the
    /// fail screens. A fail sample's row names its bot, its run and its record's file. UTF-8 without a byte-order mark.
    /// </summary>
    public static class LotBenchFiles
    {
        public const string SamplesHeader = "level_id,check,answer,ran_out,nodes,largest_solve,solves,profile,run,record";

        private static readonly Encoding Utf8WithoutMark = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

        public static string SamplesFileName => LotBenchPlan.Pack.Value + ".bench.csv";

        public static void Write(IReadOnlyList<BenchSample> samples, IReadOnlyList<BenchFail> fails, string directory)
        {
            Directory.CreateDirectory(directory);
            WriteText(directory, SamplesFileName, Csv(samples));
            var levelsWritten = new HashSet<string>(StringComparer.Ordinal);
            foreach (BenchFail fail in fails)
            {
                if (levelsWritten.Add(fail.Level.Id.Value))
                {
                    WriteText(directory, LotPackFiles.LevelFileName(fail.Level.Id), LotText.Write(fail.Level.Built.Level));
                }

                WriteText(directory, RecordFileName(fail), RecordJson.Write(RecordOf(fail), ExitJson.Instance));
            }
        }

        /// <summary>The header, then one row per sample in the given order; integers and fixed names, '\n' line ends.</summary>
        public static string Csv(IReadOnlyList<BenchSample> samples)
        {
            var text = new StringBuilder();
            text.Append(SamplesHeader).Append('\n');
            foreach (BenchSample sample in samples)
            {
                bool fromARun = sample.Run.TryGet(out BenchRun? run);
                text.Append(string.Join(",", sample.Level.Value, LotBench.NameOf(sample.Check), NameOf(sample.Answer), sample.RanOut ? "1" : "0",
                    Number(sample.Nodes.Value), Number(sample.LargestSolve.Value), Number(sample.Solves),
                    fromARun ? BotNames.Of(run!.Profile) : string.Empty, fromARun ? Number(run!.Run) : string.Empty,
                    fromARun ? RecordFileName(sample.Level, run!) : string.Empty)).Append('\n');
            }

            return text.ToString();
        }

        public static string RecordFileName(BenchFail fail) => RecordFileName(fail.Level.Id, new BenchRun(fail.Profile.Id, fail.Run));

        /// <summary>The record file of a bot's run on a level: {levelId}.{profile}-{run:000}.pc-record.json.</summary>
        public static string RecordFileName(LevelId level, BenchRun run) => string.Concat(
            level.Value, ".", BotNames.Of(run.Profile).ToLowerInvariant(), "-", run.Run.ToString("000", CultureInfo.InvariantCulture), ".pc-record.json");

        /// <summary>The fail position as a Campaign record of the bot's moves, with no time between them.</summary>
        public static ActionRecord<Exit> RecordOf(BenchFail fail) => new(
            GameKind.Jam,
            PlayMode.Campaign,
            new LevelRef(LotBenchPlan.Pack, fail.Level.Id, LotGrading.FingerprintOf(fail.Level.Built.Level)),
            LotText.RulesVersion,
            ReadOnlyArray.CopyOf(fail.Moves.Select(move => (RecordAction<Exit>)new RecordAction<Exit>.Move(move, new ElapsedMs(0)))));

        /// <summary>The fixed name the samples file writes for an answer.</summary>
        public static string NameOf(BenchAnswer answer) => answer switch
        {
            BenchAnswer.Found => "Found",
            BenchAnswer.Unsolvable => "Unsolvable",
            BenchAnswer.BudgetExceeded => "BudgetExceeded",
            BenchAnswer.Graded => "Graded",
            BenchAnswer.NeedsGuess => "NeedsGuess",
            BenchAnswer.Unique => "Unique",
            BenchAnswer.Multiple => "Multiple",
            BenchAnswer.Contradiction => "Contradiction",
            BenchAnswer.Yes => "Yes",
            BenchAnswer.No => "No",
            BenchAnswer.SpareUnavailable => "SpareUnavailable",
            BenchAnswer.Unknown => "Unknown",
            BenchAnswer.Winnable => "Winnable",
            BenchAnswer.NotWinnable => "NotWinnable",
            BenchAnswer.Capacity => "Capacity",
            BenchAnswer.Deduction => "Deduction",
            _ => throw new ArgumentOutOfRangeException(nameof(answer), answer, "Unknown bench answer."),
        };

        private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

        private static void WriteText(string directory, string fileName, string text) =>
            File.WriteAllText(Path.Combine(directory, fileName), text, Utf8WithoutMark);
    }
}
