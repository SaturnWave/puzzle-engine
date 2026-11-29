using System;
using System.IO;
using PuzzleCore.Jam;

namespace PuzzleCore.Tests.Support
{
    /// <summary>
    /// The content plans the repository holds (P10), each read once from packs/jam. The golden plan is today's settings,
    /// which every golden pin, the covered sample and the calibration keep.
    /// </summary>
    internal static class Plans
    {
        public const string GoldenPath = "packs/jam/golden/golden.plan.json";

        public const string CampaignPath = "packs/jam/campaign-jam.plan.json";

        private static readonly Lazy<LotContentPlan> GoldenPlan = new(() => Read(GoldenPath));

        private static readonly Lazy<LotContentPlan> CampaignPlan = new(() => Read(CampaignPath));

        public static LotContentPlan Golden => GoldenPlan.Value;

        /// <summary>The campaign's provisional plan (P10), which the committed campaign pack is built from.</summary>
        public static LotContentPlan Campaign => CampaignPlan.Value;

        /// <summary>The campaign plan's slot count; a campaign that runs on without end is a broken repository, so that throws.</summary>
        public static int CampaignLength => Campaign.Length.TryGet(out int length)
            ? length
            : throw new InvalidOperationException(CampaignPath + " runs on without end.");

        /// <summary>The plan in the repository file; a file that does not read is a broken repository, so that throws.</summary>
        public static LotContentPlan Read(string relativePath) =>
            LotPlanJson.Read(File.ReadAllText(RepositoryLayout.FullPath(relativePath))) is LotPlanReadResult.Read read
                ? read.Plan
                : throw new InvalidOperationException(relativePath + " is not a plan the engine reads.");
    }
}
