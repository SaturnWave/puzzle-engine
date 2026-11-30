using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PuzzleCore;
using PuzzleCore.Json;

namespace PuzzleEconomy
{
    /// <summary>What loading an economy settings file and its data gave. Closed set.</summary>
    public abstract record EconomyLoadResult
    {
        private EconomyLoadResult()
        {
        }

        /// <summary>The inputs, ready to simulate, and the base and sweep runs the settings file asks for.</summary>
        public sealed record Loaded(EconomyInputs Inputs, EconomyRun BaseRun, EconomyRun SweepRun) : EconomyLoadResult;

        /// <summary>Why the files give no inputs, one line each, naming the file.</summary>
        public sealed record Refused(ReadOnlyArray<string> Problems) : EconomyLoadResult;
    }

    /// <summary>
    /// Loads an economy settings file (pc-econ-settings) and the files it names, which sit in its own folder: the player
    /// profiles (pc-econ-profiles), the campaign's odds and the greybox forms' odds ({packId}.odds.csv). Every file is read
    /// as UTF-8; a file that cannot be read, or holds problems, is reported by name and nothing is simulated.
    /// </summary>
    public static class EconomyFiles
    {
        public static EconomyLoadResult Load(string settingsPath)
        {
            string folder = Path.GetDirectoryName(Path.GetFullPath(settingsPath)) ?? ".";
            var problems = new List<string>();
            Option<EconomySettingsFile> settings = Read(settingsPath, problems, EconomyJson.ReadSettings);
            if (!settings.TryGet(out EconomySettingsFile? file))
            {
                return Refused(problems);
            }

            Option<ReadOnlyArray<PlayerProfile>> profiles = Read(Path.Combine(folder, file.Data.Profiles), problems, EconomyJson.ReadProfiles);
            Option<OddsTable> campaign = ReadOdds(Path.Combine(folder, file.Data.Campaign), problems);
            var forms = new List<OddsTable>();
            foreach (string form in file.Data.Greybox)
            {
                if (ReadOdds(Path.Combine(folder, form), problems).TryGet(out OddsTable? odds))
                {
                    forms.Add(odds);
                }
            }

            if (problems.Count > 0 || !profiles.TryGet(out ReadOnlyArray<PlayerProfile> players) || !campaign.TryGet(out OddsTable? campaignOdds))
            {
                return Refused(problems);
            }

            try
            {
                var inputs = new EconomyInputs(file.Settings, players, campaignOdds, ReadOnlyArray.CopyOf(forms), file.Data.FirstCoupleLevel);
                return new EconomyLoadResult.Loaded(inputs, file.BaseRun, file.SweepRun);
            }
            catch (ArgumentException problem)
            {
                return Refused(new List<string> { settingsPath + ": the files do not fit together: " + problem.Message });
            }
        }

        private static Option<OddsTable> ReadOdds(string path, List<string> problems) =>
            Read<OddsTable>(path, problems, text => OddsCsv.Read(text) switch
            {
                OddsReadResult.Read read => new EconomyReadResult<OddsTable>.Read(read.Table),
                OddsReadResult.Invalid invalid => new EconomyReadResult<OddsTable>.Invalid(invalid.Problems),
                _ => throw new InvalidOperationException("OddsReadResult is a closed set."),
            });

        /// <summary>The file's value, or None after adding its problems, or why it cannot be read, each line naming the file.</summary>
        private static Option<T> Read<T>(string path, List<string> problems, Func<string, EconomyReadResult<T>> reader)
        {
            string text;
            try
            {
                text = File.ReadAllText(path, System.Text.Encoding.UTF8);
            }
            catch (IOException problem)
            {
                problems.Add(path + ": cannot be read: " + problem.Message);
                return Option.None<T>();
            }
            catch (UnauthorizedAccessException problem)
            {
                problems.Add(path + ": cannot be read: " + problem.Message);
                return Option.None<T>();
            }

            switch (reader(text))
            {
                case EconomyReadResult<T>.Read read:
                    return Option.Some(read.Value);
                case EconomyReadResult<T>.Invalid invalid:
                    problems.AddRange(invalid.Problems.Select((FileProblem problem) => path + ": " + problem.ToString()));
                    return Option.None<T>();
                default:
                    throw new InvalidOperationException("EconomyReadResult is a closed set.");
            }
        }

        private static EconomyLoadResult Refused(List<string> problems) => new EconomyLoadResult.Refused(ReadOnlyArray.CopyOf(problems));
    }
}
