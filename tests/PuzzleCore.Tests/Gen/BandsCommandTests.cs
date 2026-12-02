using System;
using System.IO;
using System.Text;
using PuzzleCore.Gen;
using PuzzleCore.Tests.Support;
using Xunit;

namespace PuzzleCore.Tests.Gen
{
    /// <summary>
    /// The bands command as a user runs it (P13's rehearsal): the built CLI in its own process, reading the cut greybox's
    /// forms as the greybox command writes them and sim's reports as the sim command writes them. It prints the report and,
    /// with an output folder, writes it with its two CSV files; any problem with its arguments or files exits 2, named in
    /// one line.
    /// </summary>
    public sealed class BandsCommandTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "puzzle-bands-cli-" + Guid.NewGuid().ToString("N"));

        public BandsCommandTests()
        {
            Directory.CreateDirectory(_folder);
            LotGreyboxFiles.Write(CutGreybox.Build, FormsFolder);
            foreach (GreyboxForm form in GreyboxBuild.Forms)
            {
                LotSimFiles.Write(CutGreybox.Sim(form), SimFolder);
                LotSimFiles.WriteLevelTexts(CutGreybox.Sim(form), SimFolder);
            }
        }

        private string FormsFolder => Path.Combine(_folder, "forms");

        private string SimFolder => Path.Combine(_folder, "sim");

        private static GreyboxBotLines Expected => GreyboxBandLines.Of(CutGreybox.Pack, CutGreybox.Files(GreyboxForm.A), CutGreybox.Files(GreyboxForm.B)) is GreyboxBotLinesResult.Computed computed
            ? computed.Lines
            : throw new InvalidOperationException("The cut greybox's files do not give the bands' lines.");

        public void Dispose()
        {
            if (Directory.Exists(_folder))
            {
                Directory.Delete(_folder, recursive: true);
            }
        }

        [Fact]
        public void Bands_prints_the_report_and_writes_it_with_its_two_tables()
        {
            string output = Path.Combine(_folder, "out");

            CliResult result = CliProcess.Run("bands", "greybox-cli", SimFolder, FormsFolder, output);

            Assert.Equal((0, GreyboxBandsReport.Text(Expected) + "wrote the report to " + output + "\n"), (result.ExitCode, result.Output));
            Assert.Equal(GreyboxBandsReport.Text(Expected), File.ReadAllText(Path.Combine(output, "greybox-cli.bands.txt"), Encoding.UTF8));
            Assert.Equal(GreyboxBandsReport.FiguresCsv(Expected), File.ReadAllText(Path.Combine(output, "greybox-cli.bands.csv"), Encoding.UTF8));
            Assert.Equal(GreyboxBandsReport.BoardsCsv(Expected), File.ReadAllText(Path.Combine(output, "greybox-cli.bands-boards.csv"), Encoding.UTF8));
        }

        [Fact]
        public void Bands_without_an_output_folder_prints_the_report_only()
        {
            CliResult result = CliProcess.Run("bands", "greybox-cli", SimFolder, FormsFolder);

            Assert.Equal((0, GreyboxBandsReport.Text(Expected)), (result.ExitCode, result.Output));
        }

        [Fact]
        public void Bands_names_a_file_it_cannot_read()
        {
            File.Delete(Path.Combine(SimFolder, "greybox-cli-b.sim-fails.csv"));

            CliResult result = CliProcess.Run("bands", "greybox-cli", SimFolder, FormsFolder);

            Assert.Equal(2, result.ExitCode);
            Assert.StartsWith("cannot read " + Path.Combine(SimFolder, "greybox-cli-b.sim-fails.csv") + ": ", result.Output, StringComparison.Ordinal);
            Assert.Single(result.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries));
        }

        [Fact]
        public void Bands_refuses_a_file_that_is_not_what_it_should_be()
        {
            string simReport = Path.Combine(SimFolder, "greybox-cli-a.sim.csv");
            string presentation = Path.Combine(FormsFolder, "greybox-cli-b.presentation.json");
            File.WriteAllText(simReport, "level_id\n");
            CliResult badReport = CliProcess.Run("bands", "greybox-cli", SimFolder, FormsFolder);
            LotSimFiles.Write(CutGreybox.Sim(GreyboxForm.A), SimFolder);
            File.WriteAllText(presentation, "{}");
            CliResult badPresentation = CliProcess.Run("bands", "greybox-cli", SimFolder, FormsFolder);

            Assert.Equal((2, simReport + ": line 1 is not sim's header\n"), (badReport.ExitCode, badReport.Output));
            Assert.Equal((2, presentation + " does not read as a pc-presentation file\n"), (badPresentation.ExitCode, badPresentation.Output));
        }

        [Fact]
        public void Bands_needs_every_level_sim_played_and_refuses_a_level_of_another_build()
        {
            string first = Path.Combine(SimFolder, "greybox-cli-a-0000.pc-lot");
            File.Delete(Path.Combine(SimFolder, "greybox-cli-b-0012.pc-lot"));
            CliResult missing = CliProcess.Run("bands", "greybox-cli", SimFolder, FormsFolder);
            LotSimFiles.WriteLevelTexts(CutGreybox.Sim(GreyboxForm.B), SimFolder);
            File.Copy(Path.Combine(SimFolder, "greybox-cli-a-0001.pc-lot"), first, overwrite: true);
            CliResult otherBuild = CliProcess.Run("bands", "greybox-cli", SimFolder, FormsFolder);

            Assert.Equal(2, missing.ExitCode);
            Assert.StartsWith("cannot read " + Path.Combine(SimFolder, "greybox-cli-b-0012.pc-lot") + ": ", missing.Output, StringComparison.Ordinal);
            Assert.Equal(
                (2, "the files do not fit together: form greybox-cli-a: slot 0's level in sim's folder is not the pack's: sim played another build\n"),
                (otherBuild.ExitCode, otherBuild.Output));
        }

        [Fact]
        public void Bands_refuses_files_that_do_not_fit_together()
        {
            // Form A's reports in place of form B's.
            File.Copy(Path.Combine(SimFolder, "greybox-cli-a.sim.csv"), Path.Combine(SimFolder, "greybox-cli-b.sim.csv"), overwrite: true);
            File.Copy(Path.Combine(SimFolder, "greybox-cli-a.sim-fails.csv"), Path.Combine(SimFolder, "greybox-cli-b.sim-fails.csv"), overwrite: true);

            CliResult result = CliProcess.Run("bands", "greybox-cli", SimFolder, FormsFolder);

            Assert.Equal(
                (2, "the files do not fit together: form greybox-cli-b: slot 0 is not the same level in the pack, its presentation file and sim's report\n"),
                (result.ExitCode, result.Output));
        }

        [Fact]
        public void Bands_refuses_bad_arguments_and_an_output_folder_it_cannot_write()
        {
            string blocked = Path.Combine(_folder, "blocked.txt");
            File.WriteAllText(blocked, "not a folder");

            CliResult badPack = CliProcess.Run("bands", "Bad Pack", SimFolder, FormsFolder);
            CliResult noForms = CliProcess.Run("bands", new string('g', 63), SimFolder, FormsFolder);
            CliResult emptyFolder = CliProcess.Run("bands", "greybox-cli", SimFolder, FormsFolder, string.Empty);
            CliResult missing = CliProcess.Run("bands", "greybox-cli", SimFolder);
            CliResult cannotWrite = CliProcess.Run("bands", "greybox-cli", SimFolder, FormsFolder, blocked);

            Assert.Equal((2, "usage: bands <packId> <simDir> <formsDir> [outDir]\n"), (badPack.ExitCode, badPack.Output));
            Assert.Equal((2, "usage: bands <packId> <simDir> <formsDir> [outDir]\n"), (noForms.ExitCode, noForms.Output));
            Assert.Equal((2, "usage: bands <packId> <simDir> <formsDir> [outDir]\n"), (emptyFolder.ExitCode, emptyFolder.Output));
            Assert.Equal(2, missing.ExitCode);
            Assert.Contains("PuzzleCore.Cli bands <packId> <simDir> <formsDir> [outDir]", missing.Output, StringComparison.Ordinal);
            Assert.Equal(2, cannotWrite.ExitCode);
            Assert.StartsWith(GreyboxBandsReport.Text(Expected) + "cannot write the report to " + blocked + ": ", cannotWrite.Output, StringComparison.Ordinal);
            Assert.DoesNotContain("   at ", cannotWrite.Output, StringComparison.Ordinal);
        }
    }
}
