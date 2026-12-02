using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PuzzleCore.Bot;
using PuzzleCore.Randomness;
using PuzzleCore.Records;
using PuzzleCore.Search;

namespace PuzzleCore.Gen
{
    /// <summary>
    /// One profile's runs on one level as sim's two reports count them (<see cref="LotSimCsv"/>): the runs, the wins and the
    /// fails, the fails' near misses of Yes, the fails and the near misses by tenth of cleared_permille (0 for 0-99 up to 9
    /// for 900-999), and the fails by cause where sim worked causes out (Planner3's; the rest count as without a cause).
    /// </summary>
    public sealed record SimTally(
        int Runs,
        int Won,
        int Fails,
        int NearMisses,
        ReadOnlyArray<int> FailsByTenth,
        ReadOnlyArray<int> NearMissesByTenth,
        int CapacityFails,
        int DeductionFails,
        int UnknownCauseFails)
    {
        /// <summary>The tenths of cleared_permille a report counts: 0 to 9.</summary>
        public const int Tenths = 10;

        /// <summary>The near misses at cleared_permille 700 or more (Q81's late tenths, 7-9).</summary>
        public int LateNearMisses => Enumerable.Range(LotSim.LateFailFrom / 100, Tenths - (LotSim.LateFailFrom / 100)).Sum(tenth => NearMissesByTenth[tenth]);

        /// <summary>The fails without a worked-out cause.</summary>
        public int FailsWithoutCause => Fails - CapacityFails - DeductionFails - UnknownCauseFails;
    }

    /// <summary>A level of sim's reports: its id, slot, kind and rung, and each profile's tally in the reports' order.</summary>
    public sealed record SimReportLevel(LevelId Id, LevelIndex Slot, LevelKind Kind, Option<DeductionRung> Rung, IReadOnlyDictionary<BotProfileId, SimTally> Profiles);

    /// <summary>sim's two reports of one pack, read back: its levels in the reports' order.</summary>
    public sealed record SimReport(ReadOnlyArray<SimReportLevel> Levels);

    /// <summary>sim's two reports read back, or the first problem found, with the file and line it is on. Closed set.</summary>
    public abstract record SimReportResult
    {
        private SimReportResult()
        {
        }

        public sealed record Read(SimReport Report) : SimReportResult;

        /// <summary>The problem in the user's words: which file, which line (from 1) and what is wrong.</summary>
        public sealed record Invalid(string Problem) : SimReportResult;
    }

    /// <summary>
    /// Reads sim's two reports of one pack back (P13's band rehearsal): {packId}.sim.csv and {packId}.sim-fails.csv, as
    /// <see cref="LotSimCsv"/> writes them. Reading is strict: each header must be the writer's, every row must have its
    /// fields, the names must be the reports' fixed names and the numbers invariant integers; a level must list every
    /// profile with every end reason in the writer's order, and the fails report must count exactly each level's and
    /// profile's fails and near misses. A report sim did not write is refused, never guessed at.
    /// </summary>
    public static class SimReportReader
    {
        private static readonly BotEndReason[] EndReasons = Enum.GetValues<BotEndReason>();

        public static SimReportResult Read(string simCsv, string failsCsv, string simFileName, string failsFileName)
        {
            var levels = new List<LevelBuilder>();
            var byId = new Dictionary<string, LevelBuilder>(StringComparer.Ordinal);
            string? problem = ReadSim(simCsv, simFileName, levels, byId) ?? ReadFails(failsCsv, failsFileName, byId) ?? CheckFailsCounted(levels, failsFileName);
            return problem is not null
                ? new SimReportResult.Invalid(problem)
                : new SimReportResult.Read(new SimReport(ReadOnlyArray.CopyOf(levels.Select(level => level.Build()))));
        }

        private static string? ReadSim(string text, string fileName, List<LevelBuilder> levels, Dictionary<string, LevelBuilder> byId)
        {
            if (!LinesOf(text).TryGet(out string[]? lines))
            {
                return fileName + ": the report does not end its last line with a line end, as sim writes it";
            }

            if (lines[0] != LotSimCsv.Header)
            {
                return fileName + ": line 1 is not sim's header";
            }

            int fields = LotSimCsv.Header.Split(',').Length;
            for (int index = 1; index < lines.Length; index++)
            {
                string at = fileName + ": line " + Number(index + 1) + " ";
                string[] row = lines[index].Split(',');
                if (row.Length != fields)
                {
                    return at + "has " + Number(row.Length) + " fields, not " + Number(fields);
                }

                if (!LevelId.Parse(row[0]).TryGet(out LevelId id) || !TryCount(row[1], out int slot) || !ContractNames.KindNamed(row[2]).TryGet(out LevelKind kind))
                {
                    return at + "does not start with a level id, a slot and a level kind";
                }

                Option<DeductionRung> rung = row[3].Length == 0 ? Option.None<DeductionRung>() : ContractNames.RungNamed(row[3]);
                if (row[3].Length > 0 && !rung.HasValue)
                {
                    return at + "has an unknown rung " + row[3];
                }

                if (!ProfileNamed(row[4]).TryGet(out BotProfileId profile) || !EndReasonNamed(row[5]).TryGet(out BotEndReason reason) || !TryCount(row[6], out int runs))
                {
                    return at + "does not name a profile, an end reason and its runs";
                }

                bool isFail = LotSim.IsFail(reason);
                if (!TryCountOrEmpty(row[7], isFail, out int nearMissYes))
                {
                    return at + (isFail ? "has no near-miss count on a fail reason" : "has a near-miss count on a reason that is no fail");
                }

                if (!byId.TryGetValue(id.Value, out LevelBuilder? level))
                {
                    if (levels.Count > 0 && !levels[^1].IsComplete)
                    {
                        return at + "starts level " + id.Value + " before " + levels[^1].Id.Value + " lists every profile and end reason";
                    }

                    level = new LevelBuilder(id, new LevelIndex(slot), kind, rung);
                    levels.Add(level);
                    byId.Add(id.Value, level);
                }
                else if (level != levels[^1])
                {
                    return at + "comes back to level " + id.Value + " after another level";
                }

                string? wrong = level.AddRow(new LevelIndex(slot), kind, rung, profile, reason, runs, nearMissYes);
                if (wrong is not null)
                {
                    return at + wrong;
                }
            }

            if (levels.Count > 0 && !levels[^1].IsComplete)
            {
                return fileName + ": level " + levels[^1].Id.Value + " does not list every profile and end reason";
            }

            return null;
        }

        private static string? ReadFails(string text, string fileName, Dictionary<string, LevelBuilder> byId)
        {
            if (!LinesOf(text).TryGet(out string[]? lines))
            {
                return fileName + ": the report does not end its last line with a line end, as sim writes it";
            }

            if (lines[0] != LotSimCsv.FailsHeader)
            {
                return fileName + ": line 1 is not sim's fails header";
            }

            int fields = LotSimCsv.FailsHeader.Split(',').Length;
            for (int index = 1; index < lines.Length; index++)
            {
                string at = fileName + ": line " + Number(index + 1) + " ";
                string[] row = lines[index].Split(',');
                if (row.Length != fields)
                {
                    return at + "has " + Number(row.Length) + " fields, not " + Number(fields);
                }

                if (!byId.TryGetValue(row[0], out LevelBuilder? level) || !TryCount(row[1], out int slot) || slot != level.Slot.Value)
                {
                    return at + "names a level and slot that sim's report does not list";
                }

                if (!ProfileNamed(row[2]).TryGet(out BotProfileId profile)
                    || !NearMissNamed(row[3]).TryGet(out bool isYes)
                    || !TryCount(row[4], out int tenth) || tenth >= SimTally.Tenths
                    || !CauseNamed(row[5]).TryGet(out FailCauseName cause)
                    || !TryCount(row[7], out int fails) || fails == 0)
                {
                    return at + "does not hold a profile, a near miss, a tenth 0-9, a cause and a count above zero";
                }

                bool backFits = cause is FailCauseName.Capacity or FailCauseName.Deduction ? TryCount(row[6], out _) : row[6].Length == 0;
                if (!backFits)
                {
                    return at + "has a losing_move_back that does not fit its cause";
                }

                level.AddFails(profile, isYes, tenth, cause, fails);
            }

            return null;
        }

        private static string? CheckFailsCounted(IEnumerable<LevelBuilder> levels, string fileName)
        {
            foreach (LevelBuilder level in levels)
            {
                string? wrong = level.FailsCounted();
                if (wrong is not null)
                {
                    return fileName + ": " + wrong;
                }
            }

            return null;
        }

        /// <summary>The report's lines; None unless it ends its last line with '\n', as the writer ends every line.</summary>
        private static Option<string[]> LinesOf(string text) =>
            text.Length > 0 && text[^1] == '\n' ? Option.Some(text[..^1].Split('\n')) : Option.None<string[]>();

        private static bool TryCount(string text, out int count) =>
            int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out count) && (text == "0" || text[0] != '0');

        private static bool TryCountOrEmpty(string text, bool expected, out int count)
        {
            count = 0;
            return expected ? TryCount(text, out count) : text.Length == 0;
        }

        private static Option<BotProfileId> ProfileNamed(string name) =>
            Enum.GetValues<BotProfileId>().Where(profile => BotNames.Of(profile) == name).Select(profile => Option.Some(profile)).FirstOrDefault(Option.None<BotProfileId>());

        private static Option<BotEndReason> EndReasonNamed(string name) =>
            EndReasons.Where(reason => BotNames.Of(reason) == name).Select(reason => Option.Some(reason)).FirstOrDefault(Option.None<BotEndReason>());

        /// <summary>Whether a near miss's fixed name is Yes; None for a name sim does not write.</summary>
        private static Option<bool> NearMissNamed(string name) => name switch
        {
            "Yes" => Option.Some(true),
            "No" or "SpareUnavailable" or "Unknown" => Option.Some(false),
            _ => Option.None<bool>(),
        };

        private static Option<FailCauseName> CauseNamed(string name) => name switch
        {
            "" => Option.Some(FailCauseName.None),
            "Capacity" => Option.Some(FailCauseName.Capacity),
            "Deduction" => Option.Some(FailCauseName.Deduction),
            "Unknown" => Option.Some(FailCauseName.Unknown),
            _ => Option.None<FailCauseName>(),
        };

        private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

        /// <summary>A fail's cause as the fails report names it; None when sim worked no cause out.</summary>
        private enum FailCauseName
        {
            None,
            Capacity,
            Deduction,
            Unknown,
        }

        /// <summary>One level's rows as they are read.</summary>
        private sealed class LevelBuilder
        {
            private readonly List<(BotProfileId Profile, BotEndReason Reason, int Runs, int NearMissYes)> _rows = new();
            private readonly Dictionary<BotProfileId, ProfileFails> _fails = new();

            public LevelBuilder(LevelId id, LevelIndex slot, LevelKind kind, Option<DeductionRung> rung)
            {
                Id = id;
                Slot = slot;
                Kind = kind;
                Rung = rung;
            }

            public LevelId Id { get; }

            public LevelIndex Slot { get; }

            public LevelKind Kind { get; }

            public Option<DeductionRung> Rung { get; }

            private static int RowsPerLevel => Enum.GetValues<BotProfileId>().Length * EndReasons.Length;

            public bool IsComplete => _rows.Count == RowsPerLevel;

            /// <summary>The row's problem, or null: each level lists every profile in order, each with every end reason in order.</summary>
            public string? AddRow(LevelIndex slot, LevelKind kind, Option<DeductionRung> rung, BotProfileId profile, BotEndReason reason, int runs, int nearMissYes)
            {
                if (slot != Slot || kind != Kind || !rung.Equals(Rung))
                {
                    return "gives level " + Id.Value + " another slot, kind or rung";
                }

                BotProfileId[] profiles = Enum.GetValues<BotProfileId>();
                int next = _rows.Count;
                if (next >= RowsPerLevel || profile != profiles[next / EndReasons.Length] || reason != EndReasons[next % EndReasons.Length])
                {
                    return "is not the next profile and end reason of level " + Id.Value;
                }

                if (nearMissYes > runs)
                {
                    return "counts more near misses than runs";
                }

                _rows.Add((profile, reason, runs, nearMissYes));
                return null;
            }

            public void AddFails(BotProfileId profile, bool isYes, int tenth, FailCauseName cause, int fails)
            {
                if (!_fails.TryGetValue(profile, out ProfileFails? counted))
                {
                    counted = new ProfileFails();
                    _fails.Add(profile, counted);
                }

                checked
                {
                    counted.ByTenth[tenth] += fails;
                    if (isYes)
                    {
                        counted.NearMissesByTenth[tenth] += fails;
                    }

                    switch (cause)
                    {
                        case FailCauseName.Capacity:
                            counted.Capacity += fails;
                            break;
                        case FailCauseName.Deduction:
                            counted.Deduction += fails;
                            break;
                        case FailCauseName.Unknown:
                            counted.Unknown += fails;
                            break;
                        case FailCauseName.None:
                            break;
                        default:
                            throw new InvalidOperationException("FailCauseName is a closed set.");
                    }
                }
            }

            /// <summary>Null when the fails report counts exactly each profile's fails and near misses; the problem otherwise.</summary>
            public string? FailsCounted()
            {
                foreach (BotProfileId profile in Enum.GetValues<BotProfileId>())
                {
                    SimTally tally = TallyOf(profile);
                    ProfileFails counted = _fails.TryGetValue(profile, out ProfileFails? found) ? found : new ProfileFails();
                    if (counted.ByTenth.Sum() != tally.Fails || counted.NearMissesByTenth.Sum() != tally.NearMisses)
                    {
                        return "level " + Id.Value + ", " + BotNames.Of(profile) + ": the fails report does not count the fails and near misses of sim's report";
                    }
                }

                return null;
            }

            public SimReportLevel Build() => new(
                Id,
                Slot,
                Kind,
                Rung,
                Enum.GetValues<BotProfileId>().ToDictionary(profile => profile, TallyOf));

            private SimTally TallyOf(BotProfileId profile)
            {
                var rows = _rows.Where(row => row.Profile == profile).ToList();
                ProfileFails counted = _fails.TryGetValue(profile, out ProfileFails? found) ? found : new ProfileFails();
                return new SimTally(
                    Runs: rows.Sum(row => row.Runs),
                    Won: rows.Where(row => row.Reason == BotEndReason.Won).Sum(row => row.Runs),
                    Fails: rows.Where(row => LotSim.IsFail(row.Reason)).Sum(row => row.Runs),
                    NearMisses: rows.Where(row => LotSim.IsFail(row.Reason)).Sum(row => row.NearMissYes),
                    FailsByTenth: ReadOnlyArray.CopyOf(counted.ByTenth),
                    NearMissesByTenth: ReadOnlyArray.CopyOf(counted.NearMissesByTenth),
                    CapacityFails: counted.Capacity,
                    DeductionFails: counted.Deduction,
                    UnknownCauseFails: counted.Unknown);
            }
        }

        /// <summary>A profile's fails on one level as the fails report counts them.</summary>
        private sealed class ProfileFails
        {
            public int[] ByTenth { get; } = new int[SimTally.Tenths];

            public int[] NearMissesByTenth { get; } = new int[SimTally.Tenths];

            public int Capacity { get; set; }

            public int Deduction { get; set; }

            public int Unknown { get; set; }
        }
    }
}
