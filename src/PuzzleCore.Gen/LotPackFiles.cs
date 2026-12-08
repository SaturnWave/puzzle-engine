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
    /// {packId}.grades.csv and the build report {packId}.build.csv; for the next version of a released pack, also the map
    /// from the released version, {packId}.v{packVersion}.pack-map.json (<see cref="PackMapJson"/>, Q120). Every text is
    /// written as built, in UTF-8 without a byte-order mark; the canonical texts and JSON files end without a newline.
    /// </summary>
    public static class LotPackFiles
    {
        private static readonly Encoding Utf8WithoutMark = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

        public static void Write(GradedLotPack pack, string directory) => WriteFiles(pack, LotPackWriter.ContainerOf(pack), directory);

        /// <summary>
        /// The files of the next version of a released pack (Q120, Q155): as <see cref="Write(GradedLotPack, string)"/>, with
        /// the pack one version above <paramref name="released"/>, and the map from it. Refused before any file is written,
        /// as <see cref="LotPackWriter.NextVersionOf"/> refuses.
        /// </summary>
        public static void Write(GradedLotPack pack, string directory, PackFile released)
        {
            PackUpdate update = LotPackWriter.NextVersionOf(released, pack);
            WriteFiles(pack, update.Pack, directory);
            WriteText(directory, MapFileName(pack.Pack, update.Map.NewVersion), PackMapJson.Write(update.Map));
        }

        public static string LevelFileName(LevelId level) => level.Value + ".pc-lot";

        public static string PackFileName(PackId pack) => pack.Value + ".pack.json";

        public static string PresentationFileName(PackId pack) => pack.Value + ".presentation.json";

        public static string GradesFileName(PackId pack) => pack.Value + ".grades.csv";

        public static string BuildReportFileName(PackId pack) => pack.Value + ".build.csv";

        /// <summary>
        /// The map to a version of the pack from the version before it, named by the pack and the version it leads to, so the
        /// maps of every update since the first release can ship side by side.
        /// </summary>
        public static string MapFileName(PackId pack, PackVersion version) => pack.Value + ".v" + version.ToString() + ".pack-map.json";

        internal static void WriteText(string directory, string fileName, string text) =>
            File.WriteAllText(Path.Combine(directory, fileName), text, Utf8WithoutMark);

        private static void WriteFiles(GradedLotPack pack, PackFile container, string directory)
        {
            Directory.CreateDirectory(directory);
            foreach (GradedLot lot in pack.Levels)
            {
                WriteText(directory, LevelFileName(lot.Id), LotText.Write(lot.Built.Level));
            }

            WriteText(directory, PackFileName(pack.Pack), PackJson.Write(container));
            WriteText(directory, PresentationFileName(pack.Pack), PresentationJson.Write(pack.Presentation));
            WriteText(directory, GradesFileName(pack.Pack), LotGradingCsv.Write(pack));
            WriteText(directory, BuildReportFileName(pack.Pack), LotBuildReport.Write(pack));
        }
    }
}
