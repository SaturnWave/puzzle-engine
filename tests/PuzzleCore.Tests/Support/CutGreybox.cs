using System;
using System.Collections.Generic;
using System.Linq;
using PuzzleCore.Gen;
using PuzzleCore.Jam;
using PuzzleCore.Packs;
using PuzzleCore.Randomness;

namespace PuzzleCore.Tests.Support
{
    /// <summary>
    /// The committed greybox plan cut after its first couple, a plan the CLI builds in seconds, under the pack id the greybox
    /// command's tests use (its couple's slots fit it): its text, its build, and sim on both forms' 13 levels with fail causes
    /// worked out, read back from sim's reports as the bands command reads them. Built once per test run.
    /// </summary>
    internal static class CutGreybox
    {
        /// <summary>Each form's level count: the warm-up's 11 and the couple's two.</summary>
        public const int FormLength = GreyboxPlan.WarmUpSlots + 2;

        private static readonly Lazy<GreyboxBuild> BuildValue = new(() =>
        {
            LotContentPlan content = ((LotPlanReadResult.Read)LotPlanJson.Read(FirstCoupleOnly())).Plan;
            GreyboxPlan plan = ((GreyboxPlanResult.Read)GreyboxPlan.Of(content)).Plan;
            return LotGreybox.Build(Pack, plan, WorkerCount.EveryProcessor) is GreyboxResult.Built built
                ? built.Build
                : throw new InvalidOperationException("The cut greybox plan no longer fits its build under " + Pack.Value + ".");
        });

        private static readonly Lazy<SimPack[]> SimValue = new(() => GreyboxBuild.Forms
            .Select(form => LotSim.Play(GreyboxSim.FormBuild(Build, form, FormLength), new SimSettings(WorkerCount.EveryProcessor, WithFailCauses: true)))
            .ToArray());

        private static readonly Lazy<GradedLotPack[]> GradedValue = new(() => GreyboxBuild.Forms.Select(form => Build.GradeForm(form)).ToArray());

        public static PackId Pack { get; } = PackId.Parse("greybox-cli").Or(default);

        public static GreyboxBuild Build => BuildValue.Value;

        /// <summary>sim's runs on the form's 13 levels, fail causes worked out, as the sim command plays them.</summary>
        public static SimPack Sim(GreyboxForm form) => SimValue.Value[IndexOf(form)];

        /// <summary>The form graded as the greybox command writes it.</summary>
        public static GradedLotPack Graded(GreyboxForm form) => GradedValue.Value[IndexOf(form)];

        /// <summary>
        /// The form's files as the bands command reads them: its pack and presentation file, sim's reports read back, and the
        /// level texts sim played.
        /// </summary>
        public static GreyboxFormFiles Files(GreyboxForm form)
        {
            SimPack sim = Sim(form);
            SimReport report = SimReportReader.Read(new SimCsvText("sim.csv", LotSimCsv.Write(sim)), new SimFailsCsvText("sim-fails.csv", LotSimCsv.WriteFails(sim))) is SimReportResult.Read read
                ? read.Report
                : throw new InvalidOperationException("sim's own reports no longer read back.");
            return new GreyboxFormFiles(
                LotPackWriter.ContainerOf(Graded(form)),
                Graded(form).Presentation,
                report,
                ReadOnlyArray.CopyOf(sim.Simulated.Select(level => LotText.Write(level.Built.Level))));
        }

        /// <summary>
        /// The committed greybox plan cut after its first couple: the warm-up's segments and couple 0's, and the boards they use
        /// (the plan reader refuses a board no segment uses). The file has one board and one segment per line.
        /// </summary>
        public static string FirstCoupleOnly()
        {
            string[] lines = CommittedGreybox.Text("greybox-jam.plan.json").Split('\n');
            int boards = Array.IndexOf(lines, "  \"boards\": [");
            int boardsEnd = Array.IndexOf(lines, "  ],", boards);
            int segments = Array.IndexOf(lines, "  \"segments\": [");
            int kept = CommittedGreybox.Plan.Content.Segments.Count - CommittedGreybox.Plan.Couples.Count + 1;
            string[] keptSegments = WithoutLastComma(lines.Skip(segments + 1).Take(kept));
            string[] keptBoards = WithoutLastComma(lines.Skip(boards + 1).Take(boardsEnd - boards - 1)
                .Where(board => keptSegments.Any(segment => segment.Contains("\"board\": \"" + NameOf(board) + "\"", StringComparison.Ordinal))));
            return string.Join("\n", lines.Take(boards + 1)
                .Concat(keptBoards)
                .Concat(lines.Skip(boardsEnd).Take(segments - boardsEnd + 1))
                .Concat(keptSegments)
                .Append("  ]")
                .Append("}")
                .Append(string.Empty));
        }

        private static int IndexOf(GreyboxForm form) => form switch
        {
            GreyboxForm.A => 0,
            GreyboxForm.B => 1,
            _ => throw new ArgumentOutOfRangeException(nameof(form), form, "Unknown greybox form."),
        };

        /// <summary>A board line's name: {"name": "seven-normal", ...}.</summary>
        private static string NameOf(string boardLine)
        {
            const string Start = "{\"name\": \"";
            int start = boardLine.IndexOf(Start, StringComparison.Ordinal) + Start.Length;
            return boardLine.Substring(start, boardLine.IndexOf('"', start) - start);
        }

        private static string[] WithoutLastComma(IEnumerable<string> lines)
        {
            string[] kept = lines.ToArray();
            kept[^1] = kept[^1].TrimEnd(',');
            return kept;
        }
    }
}
