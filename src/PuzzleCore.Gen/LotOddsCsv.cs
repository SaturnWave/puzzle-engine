using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using PuzzleCore.Randomness;
using PuzzleCore.Records;

namespace PuzzleCore.Gen
{
    /// <summary>
    /// The odds file {packId}.odds.csv (P14 item 3), the economy simulator's view of a pack: a header line, then one row per
    /// level and profile, in level order and <see cref="LotOdds.Profiles"/> order, of contract names and invariant integers
    /// that never need quoting, each ending with '\n' (UTF-8, no byte-order mark). A report like sim's, not a contract: the
    /// economy simulator reads it strictly and checks this header.
    /// Columns: level (the player's level number, from 1), level_id, slot, kind (Plan or Think), slack, profile, runs, the
    /// wins at three, two and one star, fails, and of the fails those with a near miss of Yes and those whose rewind reach
    /// is Winnable.
    /// </summary>
    public static class LotOddsCsv
    {
        public const string Header =
            "level,level_id,slot,kind,slack,profile,runs,won_three_stars,won_two_stars,won_one_star,fails,near_miss_yes,rewind_winnable";

        /// <summary>The file name of a pack's odds.</summary>
        public static string FileName(PackId pack) => pack.Value + ".odds.csv";

        public static string Write(IEnumerable<LevelOdds> levels)
        {
            var csv = new StringBuilder();
            csv.Append(Header).Append('\n');
            foreach (LevelOdds level in levels)
            {
                foreach (ProfileOdds profile in level.Profiles)
                {
                    csv.Append(string.Join(",", Fields(level, profile))).Append('\n');
                }
            }

            return csv.ToString();
        }

        /// <summary>Writes the pack's odds file into an existing folder and returns its path; IOException or UnauthorizedAccessException when it cannot.</summary>
        public static string WriteFile(PackId pack, IEnumerable<LevelOdds> levels, string directory)
        {
            string path = Path.Combine(directory, FileName(pack));
            File.WriteAllText(path, Write(levels), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            return path;
        }

        private static IEnumerable<string> Fields(LevelOdds level, ProfileOdds profile)
        {
            yield return Number(level.Number);
            yield return level.Id.Value;
            yield return Number(level.Slot.Value);
            yield return ContractNames.Of(level.Kind);
            yield return Number(level.Slack);
            yield return profile.Profile.Name;
            yield return Number(profile.Runs);
            yield return Number(profile.WonThreeStars);
            yield return Number(profile.WonTwoStars);
            yield return Number(profile.WonOneStar);
            yield return Number(profile.Fails);
            yield return Number(profile.NearMissYes);
            yield return Number(profile.RewindWinnable);
        }

        private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);
    }
}
