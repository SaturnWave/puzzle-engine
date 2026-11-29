using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using PuzzleCore.Jam;
using PuzzleCore.Randomness;
using PuzzleCore.Records;
using PuzzleCore.Search;
using PuzzleCore.Tests.Support;
using Xunit;

namespace PuzzleCore.Tests.Jam
{
    /// <summary>
    /// The covered-levels pin (Q30, TC10) over the sample the development plan's P3 named before its first
    /// run: every covered slot below 100 of the packs rung-sample-00 to rung-sample-24, which plans 100 D1,
    /// 100 D2 and 200 D3 slots. The CLI prints the same sample slot by slot: "rungs rung-sample 25 100".
    /// Building it takes about ten seconds, so the class builds it once.
    /// </summary>
    public sealed class CoveredSampleTests
    {
        /// <summary>
        /// Re-pinned once, with the user's approval, after P3 switched the grader to the one ladder (TC10);
        /// before the switch it was ab84a531…. Self-pinned from the generator: no independent implementation,
        /// though it was checked against a hash of the CLI's own sample output. A changed hash means generated
        /// covered content changed: stop and ask the user before re-pinning.
        /// </summary>
        private const string SamplePin = "1039e1bd72ebe6dc6e7ed4f5aec3b03e712f020252d0de40caa9c132034f149a";

        private static readonly Lazy<IReadOnlyList<string>> SampleLines = new(BuildSampleLines);

        [Fact]
        public void The_covered_sample_matches_its_pin()
        {
            Assert.Equal(SamplePin, Sha256(string.Join("\n", SampleLines.Value)));
        }

        [Fact]
        public void Every_rung_builds_at_least_nine_in_ten_of_its_planned_slots_at_exactly_that_rung()
        {
            // The P3 gate (Q17): each rung's build rate on the sample, plain rejects counted as misses. A rung
            // under 90% goes to the user with the numbers before anything is re-pinned.
            foreach (IGrouping<string, string[]> rung in SampleLines.Value.Select(line => line.Split(' ')).GroupBy(fields => fields[2]))
            {
                int planned = rung.Count();
                int built = 0;
                foreach (string[] fields in rung.Where(fields => fields[3] == "built"))
                {
                    Assert.Equal(rung.Key, fields[4]);
                    built++;
                }

                Assert.True(built * 10 >= planned * 9, rung.Key + ": built " + built.ToString(CultureInfo.InvariantCulture)
                    + " of " + planned.ToString(CultureInfo.InvariantCulture) + " planned slots.");
            }
        }

        /// <summary>
        /// One line per planned covered slot: pack, slot, planned rung, then the built level's rung, steps and
        /// fingerprint (the SHA-256 of its canonical text, covers and tags included), or REJECTED and the reason.
        /// </summary>
        private static IReadOnlyList<string> BuildSampleLines()
        {
            var lines = new List<string>();
            for (int packNumber = 0; packNumber < 25; packNumber++)
            {
                string packText = "rung-sample-" + packNumber.ToString("00", CultureInfo.InvariantCulture);
                PackId pack = PackId.Parse(packText).Or(default);
                for (int index = 0; index < 100; index++)
                {
                    var slot = new LevelIndex(index);
                    if (Plans.Golden.For(slot).Covers.TryGet(out CoverPlan? plan))
                    {
                        string head = packText + " " + index.ToString("0000", CultureInfo.InvariantCulture) + " " + ContractNames.Of(plan.Rung);
                        lines.Add(head + " " + Outcome(LotPackBuilder.Build(pack, slot, Plans.Golden)));
                    }
                }
            }

            return lines;
        }

        private static string Outcome(BuildResult result) => result switch
        {
            BuildResult.Built built when built.Level.Deduction.TryGet(out DeductionGrade.Graded? grade) => string.Concat(
                "built ", ContractNames.Of(grade.Rung), " ", grade.Steps.Value.ToString(CultureInfo.InvariantCulture), " ", LotText.Fingerprint(built.Level.Level)),
            BuildResult.Rejected rejected => "REJECTED " + rejected.Reason.ToString(),
            _ => throw new InvalidOperationException("A covered slot built without a deduction grade."),
        };

        private static string Sha256(string text) =>
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
    }
}
