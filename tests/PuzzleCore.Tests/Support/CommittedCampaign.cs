using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using PuzzleCore.Jam;
using PuzzleCore.Packs;

namespace PuzzleCore.Tests.Support
{
    /// <summary>One line of a build report after its header: the id the slot would have had, its slot, the reason and the tries' failures.</summary>
    internal sealed record ReportedReject(string LevelId, int Slot, BuildFailure Reason, IReadOnlyList<TryFailure> GeneratorTries);

    /// <summary>
    /// The campaign pack the repository holds in packs/jam, which the CLI embeds for validate and the playtest loads, with
    /// the presentation file and the build report beside it: since P10 built from the campaign's plan
    /// (<see cref="Plans.Campaign"/>), with its bot gates. Each file is read once; one that does not read is a broken
    /// repository, so that throws.
    /// </summary>
    internal static class CommittedCampaign
    {
        private const string Folder = "packs/jam/";

        private static readonly Lazy<PackFile> CampaignContainer = new(() =>
            PackJson.Read(Text("campaign-jam.pack.json")) is PackReadResult.Read read
                ? read.File
                : throw new InvalidOperationException("The committed campaign pack does not read."));

        private static readonly Lazy<LotPack> CampaignPack = new(() =>
            LotPackLoader.Load(CampaignContainer.Value) is LotPackLoadResult.Loaded loaded
                ? loaded.Pack
                : throw new InvalidOperationException("The committed campaign pack does not load."));

        private static readonly Lazy<PresentationFile> CampaignPresentation = new(() =>
            PresentationJson.Read(Text("campaign-jam.presentation.json")) is PresentationReadResult.Read read
                ? read.File
                : throw new InvalidOperationException("The committed campaign presentation file does not read."));

        private static readonly Lazy<string[]> ReportLines = new(() => Text("campaign-jam.build.csv").Split('\n', StringSplitOptions.RemoveEmptyEntries));

        /// <summary>The pack file as read, before its levels are loaded.</summary>
        public static PackFile Container => CampaignContainer.Value;

        /// <summary>The pack with every level loaded, in slot order.</summary>
        public static LotPack Pack => CampaignPack.Value;

        /// <summary>The grades of the pack's levels, in the pack's order.</summary>
        public static PresentationFile Presentation => CampaignPresentation.Value;

        /// <summary>The build report's first line.</summary>
        public static string ReportHeader => ReportLines.Value[0];

        /// <summary>The slots the build report lists after its header, in its order.</summary>
        public static IReadOnlyList<ReportedReject> Rejects => ReportLines.Value.Skip(1).Select(RejectOf).ToArray();

        /// <summary>The pack's level of the slot; the slot must be one the pack holds.</summary>
        public static LotLevel Level(int slot) => Pack.Levels.Single(level => level.Slot.Value == slot).Lot;

        private static ReportedReject RejectOf(string line)
        {
            string[] fields = line.Split(',');
            if (fields.Length != 4)
            {
                throw new InvalidOperationException("A build report line has four fields: " + line);
            }

            TryFailure[] tries = fields[3].Length == 0 ? Array.Empty<TryFailure>() : fields[3].Split(';').Select(Named<TryFailure>).ToArray();
            return new ReportedReject(fields[0], int.Parse(fields[1], NumberStyles.None, CultureInfo.InvariantCulture), Named<BuildFailure>(fields[2]), tries);
        }

        /// <summary>The member with exactly this name; a misspelt or numeric name is a broken repository, so that throws.</summary>
        private static TEnum Named<TEnum>(string name)
            where TEnum : struct, Enum =>
            Enum.GetNames<TEnum>().Contains(name, StringComparer.Ordinal)
                ? Enum.Parse<TEnum>(name)
                : throw new InvalidOperationException("A build report names no " + typeof(TEnum).Name + " " + name + ".");

        private static string Text(string file) => File.ReadAllText(RepositoryLayout.FullPath(Folder + file));
    }
}
