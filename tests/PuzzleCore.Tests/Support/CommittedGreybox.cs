using System;
using System.Globalization;
using System.IO;
using System.Linq;
using PuzzleCore.Gen;
using PuzzleCore.Packs;
using PuzzleCore.Randomness;

namespace PuzzleCore.Tests.Support
{
    /// <summary>
    /// The greybox build (P12, Q88) the repository holds in packs/jam/greybox: its plan, both forms' pack and presentation
    /// files and the build's two reports. "greybox greybox-jam-1 &lt;outDir&gt; --plan packs/jam/greybox/greybox-jam.plan.json"
    /// writes them, with the forms' level texts, grading reports and build reports, which are not committed. The build the
    /// plan makes now is built once per test run, as are its graded forms. A file that does not read, or a plan that no
    /// longer fits the build, is a broken repository, so that throws.
    /// </summary>
    internal static class CommittedGreybox
    {
        public const string Folder = "packs/jam/greybox/";

        public const string PlanPath = Folder + "greybox-jam.plan.json";

        private static readonly Lazy<GreyboxPlan> GreyboxPlanValue = new(() =>
            GreyboxPlan.Of(Plans.Read(PlanPath)) is GreyboxPlanResult.Read read
                ? read.Plan
                : throw new InvalidOperationException(PlanPath + " is no greybox plan."));

        private static readonly Lazy<GreyboxBuild> BuildValue = new(() => LotGreybox.Build(Pack, Plan, WorkerCount.EveryProcessor) switch
        {
            GreyboxResult.Built built => built.Build,
            GreyboxResult.Misfit misfit => throw new InvalidOperationException(string.Concat(
                PlanPath, " no longer fits its build: warm-up slots left out [",
                string.Join(",", misfit.WarmUpRejected.Select(rejected => rejected.Slot.ToString())), "], couples that do not fit [",
                string.Join(",", misfit.MisfitCouples.Select(couple => couple.Couple.ToString(CultureInfo.InvariantCulture))), "]")),
            _ => throw new InvalidOperationException("GreyboxResult is a closed set."),
        });

        private static readonly Lazy<GradedLotPack> FormA = new(() => Build.GradeForm(GreyboxForm.A));

        private static readonly Lazy<GradedLotPack> FormB = new(() => Build.GradeForm(GreyboxForm.B));

        /// <summary>The build's pack id, which the candidates are built and measured under, and which the plan's slot counts fit.</summary>
        public static PackId Pack { get; } = PackId.Parse("greybox-jam-1").Or(default);

        public static GreyboxPlan Plan => GreyboxPlanValue.Value;

        /// <summary>The build the committed plan makes now.</summary>
        public static GreyboxBuild Build => BuildValue.Value;

        /// <summary>The form as the build makes it now, graded once per test run.</summary>
        public static GradedLotPack GradedForm(GreyboxForm form) => form switch
        {
            GreyboxForm.A => FormA.Value,
            GreyboxForm.B => FormB.Value,
            _ => throw new ArgumentOutOfRangeException(nameof(form), form, "Unknown greybox form."),
        };

        /// <summary>The form's pack id, greybox-jam-1-a or greybox-jam-1-b.</summary>
        public static PackId FormPack(GreyboxForm form) => GreyboxBuild.FormPackOf(Pack, form).Or(default);

        /// <summary>The committed form's pack file, as read.</summary>
        public static PackFile Container(GreyboxForm form) =>
            PackJson.Read(Text(LotPackFiles.PackFileName(FormPack(form)))) is PackReadResult.Read read
                ? read.File
                : throw new InvalidOperationException("The committed greybox form " + form.ToString() + " does not read.");

        /// <summary>The committed form's presentation file, as read.</summary>
        public static PresentationFile Presentation(GreyboxForm form) =>
            PresentationJson.Read(Text(LotPackFiles.PresentationFileName(FormPack(form)))) is PresentationReadResult.Read read
                ? read.File
                : throw new InvalidOperationException("The committed greybox form " + form.ToString() + "'s presentation file does not read.");

        /// <summary>A committed file's text.</summary>
        public static string Text(string file) => File.ReadAllText(RepositoryLayout.FullPath(Folder + file));
    }
}
