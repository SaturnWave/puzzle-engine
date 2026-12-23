using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PuzzleCore.Bot;
using PuzzleCore.Bot.Jam;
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

        /// <summary>The fails at cleared_permille 700 or more (Q81's late tenths, 7-9).</summary>
        public int LateFails => LateTenths.Sum(tenth => FailsByTenth[tenth]);

        /// <summary>The near misses at cleared_permille 700 or more (Q81's late tenths, 7-9).</summary>
        public int LateNearMisses => LateTenths.Sum(tenth => NearMissesByTenth[tenth]);

        /// <summary>The fails without a worked-out cause.</summary>
        public int FailsWithoutCause => Fails - CapacityFails - DeductionFails - UnknownCauseFails;

        private static IEnumerable<int> LateTenths => Enumerable.Range(LotSim.LateFailFrom / 100, Tenths - (LotSim.LateFailFrom / 100));
    }

    /// <summary>A level of sim's reports: its id, slot, kind and rung, and each profile's tally.</summary>
    public sealed record SimReportLevel(LevelId Id, LevelIndex Slot, LevelKind Kind, Option<DeductionRung> Rung, IReadOnlyDictionary<BotProfileId, SimTally> Profiles);

    /// <summary>sim's two reports of one pack, read back: its levels in the reports' order.</summary>
    public sealed record SimReport(ReadOnlyArray<SimReportLevel> Levels);

    /// <summary>{packId}.sim.csv as read: its file name, for the problems, and its text.</summary>
    public sealed record SimCsvText(string FileName, string Text);

    /// <summary>{packId}.sim-fails.csv as read: its file name, for the problems, and its text.</summary>
    public sealed record SimFailsCsvText(string FileName, string Text);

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
    /// Reads sim's two reports of one Covered Lot pack back (P13's band rehearsal), as <see cref="LotSimCsv"/> writes them.
    /// Reading is strict, and a report sim did not write is refused, never guessed at:
    /// <list type="bullet">
    /// <item>each header must be the writer's, and the last line must end with '\n';</item>
    /// <item>a level lists Covered Lot's profiles in their order (<see cref="LotBots.Profiles"/>; another game appends its own
    /// to the shared profile ids), each with every end reason in the writer's order, before the next level starts;</item>
    /// <item>every field is the writer's: fixed names, and invariant integers with no sign or leading zero; a Covered Lot run
    /// ends Won or SlotsFull, a fail's four near-miss counts add up to its runs and none is Unknown, its per mille is its
    /// Yes count's, and the near-miss columns are empty on the other reasons; a profile's runs fit an int;</item>
    /// <item>the fails report repeats no row, gives a cause and a losing move only where sim works them out (Planner3), and
    /// counts exactly each level's and profile's fails and near misses.</item>
    /// </list>
    /// </summary>
    public static class SimReportReader
    {
        private static readonly BotProfileId[] Profiles = LotBots.Profiles.Select(profile => profile.Id).ToArray();

        // The writer lists every member of the closed set, in its fixed order.
        private static readonly BotEndReason[] EndReasons = Enum.GetValues<BotEndReason>();

        public static SimReportResult Read(SimCsvText sim, SimFailsCsvText fails)
        {
            var levels = new List<LevelBuilder>();
            var byId = new Dictionary<string, LevelBuilder>(StringComparer.Ordinal);
            Option<string> problem = ReadSim(sim, levels, byId);
            if (!problem.HasValue)
            {
                problem = ReadFails(fails, byId);
            }

            if (!problem.HasValue)
            {
                problem = levels.Select(level => level.FailsCounted()).FirstOrDefault(found => found.HasValue, Option.None<string>());
            }

            return problem.TryGet(out string? found)
                ? new SimReportResult.Invalid(found.StartsWith("level ", StringComparison.Ordinal) ? fails.FileName + ": " + found : found)
                : new SimReportResult.Read(new SimReport(ReadOnlyArray.CopyOf(levels.Select(level => level.Build()))));
        }

        private static Option<string> ReadSim(SimCsvText sim, List<LevelBuilder> levels, Dictionary<string, LevelBuilder> byId)
        {
            if (!LinesOf(sim.Text).TryGet(out string[]? lines))
            {
                return Problem(sim.FileName + ": the report does not end its last line with a line end, as sim writes it");
            }

            if (lines[0] != LotSimCsv.Header)
            {
                return Problem(sim.FileName + ": line 1 is not sim's header");
            }

            int fields = LotSimCsv.Header.Split(',').Length;
            for (int index = 1; index < lines.Length; index++)
            {
                string at = sim.FileName + ": line " + Number(index + 1) + " ";
                string[] row = lines[index].Split(',');
                if (row.Length != fields)
                {
                    return Problem(at + "has " + Number(row.Length) + " fields, not " + Number(fields));
                }

                if (!LevelId.Parse(row[0]).TryGet(out LevelId id) || !TryCount(row[1], out int slot) || !ContractNames.KindNamed(row[2]).TryGet(out LevelKind kind))
                {
                    return Problem(at + "does not start with a level id, a slot and a level kind");
                }

                Option<DeductionRung> rung = row[3].Length == 0 ? Option.None<DeductionRung>() : ContractNames.RungNamed(row[3]);
                if (row[3].Length > 0 && !rung.HasValue)
                {
                    return Problem(at + "has an unknown rung " + row[3]);
                }

                if (!ProfileNamed(row[4]).TryGet(out BotProfileId profile) || !EndReasonNamed(row[5]).TryGet(out BotEndReason reason) || !TryCount(row[6], out int runs))
                {
                    return Problem(at + "does not name a profile, an end reason and its runs");
                }

                if (CountsProblem(row, reason, runs, out int nearMissYes).TryGet(out string? wrongCounts))
                {
                    return Problem(at + wrongCounts);
                }

                if (!byId.TryGetValue(id.Value, out LevelBuilder? level))
                {
                    if (levels.Count > 0 && !levels[^1].IsComplete)
                    {
                        return Problem(at + "starts level " + id.Value + " before " + levels[^1].Id.Value + " lists every profile and end reason");
                    }

                    level = new LevelBuilder(id, new LevelIndex(slot), kind, rung);
                    levels.Add(level);
                    byId.Add(id.Value, level);
                }
                else if (level != levels[^1])
                {
                    return Problem(at + "comes back to level " + id.Value + " after another level");
                }

                if (level.AddRow(new LevelIndex(slot), kind, rung, profile, reason, runs, nearMissYes).TryGet(out string? wrongRow))
                {
                    return Problem(at + wrongRow);
                }
            }

            return levels.Count > 0 && !levels[^1].IsComplete
                ? Problem(sim.FileName + ": level " + levels[^1].Id.Value + " does not list every profile and end reason")
                : Option.None<string>();
        }

        private static Option<string> ReadFails(SimFailsCsvText fails, Dictionary<string, LevelBuilder> byId)
        {
            if (!LinesOf(fails.Text).TryGet(out string[]? lines))
            {
                return Problem(fails.FileName + ": the report does not end its last line with a line end, as sim writes it");
            }

            if (lines[0] != LotSimCsv.FailsHeader)
            {
                return Problem(fails.FileName + ": line 1 is not sim's fails header");
            }

            int fields = LotSimCsv.FailsHeader.Split(',').Length;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (int index = 1; index < lines.Length; index++)
            {
                string at = fails.FileName + ": line " + Number(index + 1) + " ";
                string[] row = lines[index].Split(',');
                if (row.Length != fields)
                {
                    return Problem(at + "has " + Number(row.Length) + " fields, not " + Number(fields));
                }

                if (!byId.TryGetValue(row[0], out LevelBuilder? level) || !TryCount(row[1], out int slot) || slot != level.Slot.Value)
                {
                    return Problem(at + "names a level and slot that sim's report does not list");
                }

                if (!ProfileNamed(row[2]).TryGet(out BotProfileId profile)
                    || !NearMissNamed(row[3]).TryGet(out bool isYes)
                    || !TryCount(row[4], out int tenth) || tenth >= SimTally.Tenths
                    || !CauseNamed(row[5]).TryGet(out FailCauseName cause)
                    || !TryCount(row[7], out int count) || count == 0)
                {
                    return Problem(at + "does not hold a profile, a near miss, a tenth 0-9, a cause and a count above zero");
                }

                if (cause != FailCauseName.None && profile != BotProfileId.Planner3)
                {
                    return Problem(at + "gives a fail cause for " + BotNames.Of(profile) + ", whose causes sim never works out");
                }

                bool backFits = cause is FailCauseName.Capacity or FailCauseName.Deduction ? TryCount(row[6], out _) : row[6].Length == 0;
                if (!backFits)
                {
                    return Problem(at + "has a losing_move_back that does not fit its cause");
                }

                if (!seen.Add(string.Join(",", row.Take(7))))
                {
                    return Problem(at + "repeats the fails of an earlier line");
                }

                level.AddFails(profile, isYes, tenth, cause, count);
            }

            return Option.None<string>();
        }

        /// <summary>
        /// The problem with a sim row's counts after its runs, if any, with its near misses of Yes. A Covered Lot run ends Won
        /// or SlotsFull, so no other reason counts runs. On a fail reason the four near-miss counts add up to the runs, none
        /// is Unknown (sim stops on one), the per mille is the Yes count's (empty without runs) and the last-move mistakes with
        /// a Yes are among the Yes; on any other reason the near-miss columns are empty. The mistake counts lie within the runs,
        /// and the guesses are both counted or both empty.
        /// </summary>
        private static Option<string> CountsProblem(string[] row, BotEndReason reason, int runs, out int nearMissYes)
        {
            nearMissYes = 0;
            if (runs > 0 && reason is not (BotEndReason.Won or BotEndReason.SlotsFull))
            {
                return Problem("counts runs that ended " + BotNames.Of(reason) + ", which a Covered Lot run never does");
            }

            if (LotSim.IsFail(reason))
            {
                if (!TryCount(row[7], out nearMissYes) || !TryCount(row[8], out int no) || !TryCount(row[9], out int spareUnavailable)
                    || !TryCount(row[10], out int unknown) || !TryCount(row[12], out int lastMoveMistakeYes))
                {
                    return Problem("has no near-miss count on a fail reason");
                }

                if ((long)nearMissYes + no + spareUnavailable + unknown != runs)
                {
                    return Problem("has near-miss counts that do not add up to its runs");
                }

                if (unknown > 0)
                {
                    return Problem("counts Unknown near misses, on which sim stops");
                }

                if (lastMoveMistakeYes > nearMissYes)
                {
                    return Problem("counts more last-move mistakes with a Yes than near misses of Yes");
                }

                bool perMilleFits = runs == 0
                    ? row[11].Length == 0
                    : TryCount(row[11], out int perMille) && perMille == BandStatistics.PerMilleOf(nearMissYes, runs);
                if (!perMilleFits)
                {
                    return Problem("has a near-miss per mille that is not its counts'");
                }
            }
            else if (row.Skip(7).Take(6).Any(field => field.Length > 0))
            {
                return Problem("has a near-miss count on a reason that is no fail");
            }

            if (!TryCount(row[13], out int withMistake) || !TryCount(row[14], out int lastMoveMistake) || withMistake > runs || lastMoveMistake > withMistake)
            {
                return Problem("does not count its runs with a mistake within its runs");
            }

            bool guessesFit = (row[15].Length == 0 && row[16].Length == 0) || (TryCount(row[15], out _) && TryCount(row[16], out _));
            return guessesFit ? Option.None<string>() : Problem("has guesses that are neither both counted nor both empty");
        }

        /// <summary>The report's lines; None unless it ends its last line with '\n', as the writer ends every line.</summary>
        private static Option<string[]> LinesOf(string text) =>
            text.Length > 0 && text[^1] == '\n' ? Option.Some(text[..^1].Split('\n')) : Option.None<string[]>();

        /// <summary>An invariant integer as the writer writes one: digits only, with no leading zero but in "0".</summary>
        private static bool TryCount(string text, out int count) =>
            int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out count) && (text == "0" || text[0] != '0');

        private static Option<string> Problem(string text) => Option.Some(text);

        /// <summary>Covered Lot's profile of that fixed name; None for any other name.</summary>
        private static Option<BotProfileId> ProfileNamed(string name) =>
            Profiles.Where(profile => BotNames.Of(profile) == name).Select(profile => Option.Some(profile)).FirstOrDefault(Option.None<BotProfileId>());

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
            private readonly Dictionary<BotProfileId, long> _runs = new();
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

            public bool IsComplete => _rows.Count == RowsPerLevel;

            private static int RowsPerLevel => Profiles.Length * EndReasons.Length;

            /// <summary>The row's problem, if any: each level lists Covered Lot's profiles in order, each with every end reason in order.</summary>
            public Option<string> AddRow(LevelIndex slot, LevelKind kind, Option<DeductionRung> rung, BotProfileId profile, BotEndReason reason, int runs, int nearMissYes)
            {
                if (slot != Slot || kind != Kind || !rung.Equals(Rung))
                {
                    return Problem("gives level " + Id.Value + " another slot, kind or rung");
                }

                int next = _rows.Count;
                if (next >= RowsPerLevel || profile != Profiles[next / EndReasons.Length] || reason != EndReasons[next % EndReasons.Length])
                {
                    return Problem("is not the next profile and end reason of level " + Id.Value);
                }

                long total = (_runs.TryGetValue(profile, out long before) ? before : 0) + runs;
                if (total > int.MaxValue)
                {
                    return Problem("gives " + BotNames.Of(profile) + " more runs on level " + Id.Value + " than a report can count");
                }

                _runs[profile] = total;
                _rows.Add((profile, reason, runs, nearMissYes));
                return Option.None<string>();
            }

            public void AddFails(BotProfileId profile, bool isYes, int tenth, FailCauseName cause, int count)
            {
                if (!_fails.TryGetValue(profile, out ProfileFails? counted))
                {
                    counted = new ProfileFails();
                    _fails.Add(profile, counted);
                }

                // Long sums cannot overflow from a report's lines; FailsCounted then holds each to the int it must equal.
                counted.ByTenth[tenth] += count;
                if (isYes)
                {
                    counted.NearMissesByTenth[tenth] += count;
                }

                switch (cause)
                {
                    case FailCauseName.Capacity:
                        counted.Capacity += count;
                        break;
                    case FailCauseName.Deduction:
                        counted.Deduction += count;
                        break;
                    case FailCauseName.Unknown:
                        counted.Unknown += count;
                        break;
                    case FailCauseName.None:
                        break;
                    default:
                        throw new InvalidOperationException("FailCauseName is a closed set.");
                }
            }

            /// <summary>The problem, if any: the fails report must count exactly each profile's fails and near misses.</summary>
            public Option<string> FailsCounted()
            {
                foreach (BotProfileId profile in Profiles)
                {
                    (int fails, int nearMisses) = RowCounts(profile);
                    ProfileFails counted = _fails.TryGetValue(profile, out ProfileFails? found) ? found : new ProfileFails();
                    if (counted.ByTenth.Sum() != fails || counted.NearMissesByTenth.Sum() != nearMisses)
                    {
                        return Problem("level " + Id.Value + ", " + BotNames.Of(profile) + ": the fails report does not count the fails and near misses of sim's report");
                    }
                }

                return Option.None<string>();
            }

            /// <summary>The level's tallies; only once its rows and fails have been checked, so every count fits an int.</summary>
            public SimReportLevel Build() => new(Id, Slot, Kind, Rung, Profiles.ToDictionary(profile => profile, TallyOf));

            private (int Fails, int NearMisses) RowCounts(BotProfileId profile)
            {
                var fails = _rows.Where(row => row.Profile == profile && LotSim.IsFail(row.Reason)).ToList();
                return (fails.Sum(row => row.Runs), fails.Sum(row => row.NearMissYes));
            }

            private SimTally TallyOf(BotProfileId profile)
            {
                (int fails, int nearMisses) = RowCounts(profile);
                ProfileFails counted = _fails.TryGetValue(profile, out ProfileFails? found) ? found : new ProfileFails();
                return new SimTally(
                    Runs: _rows.Where(row => row.Profile == profile).Sum(row => row.Runs),
                    Won: _rows.Where(row => row.Profile == profile && row.Reason == BotEndReason.Won).Sum(row => row.Runs),
                    Fails: fails,
                    NearMisses: nearMisses,
                    FailsByTenth: ReadOnlyArray.CopyOf(counted.ByTenth.Select(count => checked((int)count))),
                    NearMissesByTenth: ReadOnlyArray.CopyOf(counted.NearMissesByTenth.Select(count => checked((int)count))),
                    CapacityFails: checked((int)counted.Capacity),
                    DeductionFails: checked((int)counted.Deduction),
                    UnknownCauseFails: checked((int)counted.Unknown));
            }
        }

        /// <summary>A profile's fails on one level as the fails report counts them.</summary>
        private sealed class ProfileFails
        {
            public long[] ByTenth { get; } = new long[SimTally.Tenths];

            public long[] NearMissesByTenth { get; } = new long[SimTally.Tenths];

            public long Capacity { get; set; }

            public long Deduction { get; set; }

            public long Unknown { get; set; }
        }
    }
}
