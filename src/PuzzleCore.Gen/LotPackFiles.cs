using System.IO;
using System.Text;
using PuzzleCore.Jam;
using PuzzleCore.Packs;
using PuzzleCore.Randomness;
using PuzzleCore.Records;

namespace PuzzleCore.Gen
{
    /// <summary>
    /// The files gen writes for a pack: each graded level's canonical text as {levelId}.pc-lot (Q66), the pack
    /// {packId}.pack.json (<see cref="PackJson"/>), the presentation file {packId}.presentation.json, the grading report
    /// {packId}.grades.csv and the build report {packId}.build.csv. Every text is written as built, in UTF-8 without a
    /// byte-order mark; the canonical texts and JSON files end without a newline.
    /// </summary>
    public static class LotPackFiles
    {
        private static readonly Encoding Utf8WithoutMark = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

        public static void Write(GradedLotPack pack, string directory)
        {
            Directory.CreateDirectory(directory);
            foreach (GradedLot lot in pack.Levels)
            {
                WriteText(directory, LevelFileName(lot.Id), LotText.Write(lot.Built.Level));
            }

            WriteText(directory, PackFileName(pack.Pack), PackJson.Write(LotPackWriter.ContainerOf(pack)));
            WriteText(directory, PresentationFileName(pack.Pack), PresentationJson.Write(pack.Presentation));
            WriteText(directory, GradesFileName(pack.Pack), LotGradingCsv.Write(pack));
            WriteText(directory, BuildReportFileName(pack.Pack), LotBuildReport.Write(pack));
        }

        public static string LevelFileName(LevelId level) => level.Value + ".pc-lot";

        public static string PackFileName(PackId pack) => pack.Value + ".pack.json";

        public static string PresentationFileName(PackId pack) => pack.Value + ".presentation.json";

        public static string GradesFileName(PackId pack) => pack.Value + ".grades.csv";

        public static string BuildReportFileName(PackId pack) => pack.Value + ".build.csv";

        internal static void WriteText(string directory, string fileName, string text) =>
            File.WriteAllText(Path.Combine(directory, fileName), text, Utf8WithoutMark);
    }
}
