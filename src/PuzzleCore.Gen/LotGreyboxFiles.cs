using System.IO;

namespace PuzzleCore.Gen
{
    /// <summary>
    /// The files the greybox command writes (P12, Q88): each form's pack files as gen writes a pack's
    /// (<see cref="LotPackFiles"/>: its level texts, the pack, the presentation file, the grading report and the build
    /// report), then the build's report (<see cref="GreyboxReport"/>). Every text is UTF-8 without a byte-order mark.
    /// </summary>
    public static class LotGreyboxFiles
    {
        public static void Write(GreyboxBuild build, string directory)
        {
            foreach (GreyboxForm form in GreyboxBuild.Forms)
            {
                LotPackFiles.Write(build.GradeForm(form), directory);
            }

            LotPackFiles.WriteText(directory, GreyboxReport.CouplesFileName(build.Pack), GreyboxReport.WriteCouples(build));
            LotPackFiles.WriteText(directory, GreyboxReport.CandidatesFileName(build.Pack), GreyboxReport.WriteCandidates(build));
        }
    }
}
