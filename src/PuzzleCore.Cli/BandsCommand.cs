using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using PuzzleCore.Gen;
using PuzzleCore.Packs;
using PuzzleCore.Randomness;

namespace PuzzleCore.Cli
{
    /// <summary>
    /// "bands &lt;packId&gt; &lt;simDir&gt; &lt;formsDir&gt; [outDir]" (P13's rehearsal, Q95): the greybox bands' bot-side lines
    /// (<see cref="GreyboxBandLines"/>) from sim's two reports on each form of the greybox build under the pack id, which
    /// "sim &lt;packId&gt; &lt;count&gt; &lt;simDir&gt; --plan &lt;greybox plan&gt;" writes into simDir, and each form's pack and
    /// presentation files in formsDir (packs/jam/greybox for the committed forms), with the level texts sim played beside its
    /// reports ({levelId}.pc-lot), which tie them to the forms' boards. It prints the report; with outDir it also
    /// writes it as {packId}.bands.txt, with {packId}.bands.csv and {packId}.bands-boards.csv (<see cref="GreyboxBandsReport"/>).
    /// No bot plays: the lines come from the files alone. Exit code 2, with the problem named, on bad arguments, a file it
    /// cannot read, a file that does not read as what it should be, files that do not fit together, or an output folder or
    /// file it cannot write; 0 once the lines are printed (and written).
    /// </summary>
    internal static class BandsCommand
    {
        private const string Usage = "usage: bands <packId> <simDir> <formsDir> [outDir]\n";

        private static readonly Encoding Utf8WithoutMark = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

        public static int Run(string packText, string simDirectory, string formsDirectory, string? outDirectory, TextWriter output)
        {
            if (!PackId.Parse(packText).TryGet(out PackId pack) || simDirectory.Length == 0 || formsDirectory.Length == 0 || outDirectory is { Length: 0 }
                || !GreyboxBuild.Forms.All(form => GreyboxBuild.FormPackOf(pack, form).HasValue))
            {
                output.Write(Usage);
                return 2;
            }

            GreyboxFormFiles[] forms = new GreyboxFormFiles[GreyboxBuild.Forms.Count];
            for (int index = 0; index < forms.Length; index++)
            {
                PackId formPack = GreyboxBuild.FormPackOf(pack, GreyboxBuild.Forms[index]).Or(default);
                if (!FormFiles(formPack, simDirectory, formsDirectory, output).TryGet(out GreyboxFormFiles? files))
                {
                    return 2;
                }

                forms[index] = files;
            }

            GreyboxBotLines lines;
            switch (GreyboxBandLines.Of(pack, forms[0], forms[1]))
            {
                case GreyboxBotLinesResult.Computed computed:
                    lines = computed.Lines;
                    break;
                case GreyboxBotLinesResult.Invalid invalid:
                    output.Write("the files do not fit together: " + invalid.Problem + "\n");
                    return 2;
                default:
                    throw new InvalidOperationException("GreyboxBotLinesResult is a closed set.");
            }

            string text = GreyboxBandsReport.Text(lines);
            output.Write(text);
            if (outDirectory is null)
            {
                return 0;
            }

            try
            {
                Directory.CreateDirectory(outDirectory);
                File.WriteAllText(Path.Combine(outDirectory, GreyboxBandsReport.TextFileName(pack)), text, Utf8WithoutMark);
                File.WriteAllText(Path.Combine(outDirectory, GreyboxBandsReport.FiguresFileName(pack)), GreyboxBandsReport.FiguresCsv(lines), Utf8WithoutMark);
                File.WriteAllText(Path.Combine(outDirectory, GreyboxBandsReport.BoardsFileName(pack)), GreyboxBandsReport.BoardsCsv(lines), Utf8WithoutMark);
            }
            catch (IOException problem)
            {
                return Refused("cannot write the report to " + outDirectory, problem, output);
            }
            catch (UnauthorizedAccessException problem)
            {
                return Refused("cannot write the report to " + outDirectory, problem, output);
            }

            output.Write("wrote the report to " + outDirectory + "\n");
            return 0;
        }

        /// <summary>A form's pack and presentation files and sim's two reports of it, read; None, with the problem written, otherwise.</summary>
        private static Option<GreyboxFormFiles> FormFiles(PackId formPack, string simDirectory, string formsDirectory, TextWriter output)
        {
            string packPath = Path.Combine(formsDirectory, LotPackFiles.PackFileName(formPack));
            string presentationPath = Path.Combine(formsDirectory, LotPackFiles.PresentationFileName(formPack));
            string simPath = Path.Combine(simDirectory, LotSimFiles.SimFileName(formPack));
            string failsPath = Path.Combine(simDirectory, LotSimFiles.FailsFileName(formPack));
            if (!TextOf(packPath, output).TryGet(out string? packText)
                || !TextOf(presentationPath, output).TryGet(out string? presentationText)
                || !TextOf(simPath, output).TryGet(out string? simText)
                || !TextOf(failsPath, output).TryGet(out string? failsText))
            {
                return Option.None<GreyboxFormFiles>();
            }

            if (!(PackJson.Read(packText) is PackReadResult.Read pack))
            {
                output.Write(packPath + " does not read as a pc-pack file\n");
                return Option.None<GreyboxFormFiles>();
            }

            if (!(PresentationJson.Read(presentationText) is PresentationReadResult.Read presentation))
            {
                output.Write(presentationPath + " does not read as a pc-presentation file\n");
                return Option.None<GreyboxFormFiles>();
            }

            SimReport report;
            switch (SimReportReader.Read(new SimCsvText(simPath, simText), new SimFailsCsvText(failsPath, failsText)))
            {
                case SimReportResult.Read sim:
                    report = sim.Report;
                    break;
                case SimReportResult.Invalid invalid:
                    output.Write(invalid.Problem + "\n");
                    return Option.None<GreyboxFormFiles>();
                default:
                    throw new InvalidOperationException("SimReportResult is a closed set.");
            }

            // The level texts sim played, which tie its report to the pack's boards.
            var played = new List<string>();
            foreach (PackLevel level in pack.File.Levels)
            {
                if (!TextOf(Path.Combine(simDirectory, LotPackFiles.LevelFileName(level.Level)), output).TryGet(out string? playedText))
                {
                    return Option.None<GreyboxFormFiles>();
                }

                played.Add(playedText);
            }

            return Option.Some(new GreyboxFormFiles(pack.File, presentation.File, report, ReadOnlyArray.CopyOf(played)));
        }

        /// <summary>The file's text; None, with why written in one line, when it cannot be read.</summary>
        private static Option<string> TextOf(string path, TextWriter output)
        {
            try
            {
                return Option.Some(File.ReadAllText(path, Encoding.UTF8));
            }
            catch (IOException problem)
            {
                Refused("cannot read " + path, problem, output);
                return Option.None<string>();
            }
            catch (UnauthorizedAccessException problem)
            {
                Refused("cannot read " + path, problem, output);
                return Option.None<string>();
            }
        }

        /// <summary>One line for the user, without a stack trace; always exit code 2.</summary>
        private static int Refused(string what, Exception problem, TextWriter output)
        {
            output.Write(what + ": " + problem.Message + "\n");
            return 2;
        }
    }
}
