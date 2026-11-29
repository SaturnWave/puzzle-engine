using System;
using System.IO;
using System.Linq;
using PuzzleCore.Jam;
using PuzzleCore.Packs;

namespace PuzzleCore.Tests.Support
{
    /// <summary>
    /// The campaign pack the repository holds, packs/jam/campaign-jam.pack.json, which the CLI embeds for validate and the
    /// playtest loads: since P10 it is built from the campaign's plan (<see cref="Plans.Campaign"/>), with its bot gates.
    /// </summary>
    internal static class CommittedCampaign
    {
        public const string Folder = "packs/jam/";

        private static readonly Lazy<PackFile> PackFile = new(() =>
            PackJson.Read(Text("campaign-jam.pack.json")) is PackReadResult.Read read
                ? read.File
                : throw new InvalidOperationException("The committed campaign pack does not read."));

        private static readonly Lazy<LotPack> Loaded = new(() =>
            LotPackLoader.Load(PackFile.Value) is LotPackLoadResult.Loaded loaded
                ? loaded.Pack
                : throw new InvalidOperationException("The committed campaign pack does not load."));

        public static PackFile File => PackFile.Value;

        public static LotPack Pack => Loaded.Value;

        /// <summary>The pack's level of the slot; the slot must be one the pack holds.</summary>
        public static LotLevel Level(int slot) => Pack.Levels.Single(level => level.Slot.Value == slot).Lot;

        /// <summary>The text of a file beside the pack in packs/jam.</summary>
        public static string Text(string file) => System.IO.File.ReadAllText(RepositoryLayout.FullPath(Folder + file));
    }
}
