using System;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using PuzzleCore.Gen;
using PuzzleCore.Packs;
using PuzzleCore.Randomness;
using PuzzleCore.Tests.Support;
using Xunit;

namespace PuzzleCore.Tests.Gen
{
    /// <summary>
    /// The golden pack pin and the presentation pin (Q30, TC14): golden-gen slots 0-99, plain and covered, as the pack
    /// writer builds them. Both are the SHA-256 of the canonical text, which is what gen writes into the files. The pack
    /// pin was checked once against a Python canonical writer over gen's level files; the grades in the presentation
    /// file are self-pinned. A changed pin means a shipped pack would change: stop and ask the user before re-pinning.
    /// </summary>
    public sealed class GoldenPackTests
    {
        private const string PackPin = "40ebdc1135f07048e59ace261194d9e230f5335e523a0562661bf026a19786eb";
        private const string PresentationPin = "ca019739d71c5c06730c3a08599f6ae6e99c6913aea34c786ab88474763558bc";

        private static readonly Lazy<GradedLotPack> Golden = new(() => LotPackWriter.Build(PackId.Parse("golden-gen").Or(default), Plans.Golden, 100));

        [Fact]
        public void The_golden_pack_matches_its_pin()
        {
            GradedLotPack golden = Golden.Value;
            Assert.Equal(100, golden.Levels.Count);
            Assert.Equal(16, golden.Levels.Count(lot => lot.Built.Level.IsCoveredLevel));

            string actual = Sha256(PackJson.Write(LotPackWriter.ContainerOf(golden)));

            Assert.True(
                actual == PackPin,
                "The golden pack changed (now " + actual + "): generated content changed. Give packs/jam/golden/golden.plan.json a new generatorVersion and ask before re-pinning (Q29, Q30).");
        }

        [Fact]
        public void The_golden_presentation_file_matches_its_pin()
        {
            string actual = Sha256(PresentationJson.Write(Golden.Value.Presentation));

            Assert.True(actual == PresentationPin, "The golden presentation file changed (now " + actual + "): ask before re-pinning (Q30).");
        }

        private static string Sha256(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
    }
}
