using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using PuzzleCore.Jam;
using PuzzleCore.Records;

namespace PuzzleCore.Gen
{
    /// <summary>
    /// The files bench writes (P9): {packId}.bench.csv, one row per measured check, and each fail position as a Campaign
    /// record {levelId}.{profile}-{run}.pc-record.json beside its level's text {levelId}.pc-lot, so "replay" reproduces it and
    /// the greybox's timing log on the reference phone (P13) can replay the fail screens. UTF-8 without a byte-order mark.
    /// </summary>
    public static class LotBenchFiles
    {
        public const string SamplesHeader = "level_id,check,answer,ran_out,nodes,largest_solve,solves";

        private static readonly Encoding Utf8WithoutMark = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

        public static string SamplesFileName => LotBenchPlan.Pack.Value + ".bench.csv";

        public static void Write(IReadOnlyList<BenchSample> samples, IReadOnlyList<BenchFail> fails, string directory)
        {
            Directory.CreateDirectory(directory);
            WriteText(directory, SamplesFileName, Csv(samples));
            var levelsWritten = new HashSet<string>(System.StringComparer.Ordinal);
            foreach (BenchFail fail in fails)
            {
                if (levelsWritten.Add(fail.Level.Id.Value))
                {
                    WriteText(directory, LotPackFiles.LevelFileName(fail.Level.Id), LotText.Write(fail.Level.Built.Level));
                }

                WriteText(directory, RecordFileName(fail), RecordJson.Write(RecordOf(fail), ExitJson.Instance));
            }
        }

        /// <summary>The header, then one row per sample in the given order; integers, '\n' line ends.</summary>
        public static string Csv(IReadOnlyList<BenchSample> samples)
        {
            var text = new StringBuilder();
            text.Append(SamplesHeader).Append('\n');
            foreach (BenchSample sample in samples)
            {
                text.Append(string.Join(",", sample.Level.Value, LotBench.NameOf(sample.Check), sample.Answer, sample.RanOut ? "1" : "0",
                    Number(sample.Nodes.Value), Number(sample.LargestSolve.Value), Number(sample.Solves))).Append('\n');
            }

            return text.ToString();
        }

        public static string RecordFileName(BenchFail fail) => string.Concat(
            fail.Level.Id.Value, ".", fail.Profile.Name.ToLowerInvariant(), "-", fail.Run.ToString("000", CultureInfo.InvariantCulture), ".pc-record.json");

        /// <summary>The fail position as a Campaign record of the bot's moves, with no time between them.</summary>
        public static ActionRecord<Exit> RecordOf(BenchFail fail) => new(
            GameKind.Jam,
            PlayMode.Campaign,
            new LevelRef(LotBenchPlan.Pack, fail.Level.Id, LotGrading.FingerprintOf(fail.Level.Built.Level)),
            LotText.RulesVersion,
            ReadOnlyArray.CopyOf(fail.Moves.Select(move => (RecordAction<Exit>)new RecordAction<Exit>.Move(move, new ElapsedMs(0)))));

        private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

        private static void WriteText(string directory, string fileName, string text) =>
            File.WriteAllText(Path.Combine(directory, fileName), text, Utf8WithoutMark);
    }
}
