using System;
using System.Collections.Generic;
using System.Linq;
using PuzzleCore.Bot;
using PuzzleCore.Bot.Jam;
using PuzzleCore.Jam;
using PuzzleCore.Play;
using PuzzleCore.Randomness;
using PuzzleCore.Records;
using PuzzleCore.Rules;
using PuzzleCore.Search;

namespace PuzzleCore.Gen
{
    /// <summary>How many stars a win earns (the brief's "Stars (peak par)"). Closed set; the value is the count.</summary>
    public enum WinStars
    {
        One = 1,
        Two = 2,
        Three = 3,
    }

    /// <summary>The brief's star rule: three when the peak equals PeakPar, two at PeakPar + 1, one for any other win.</summary>
    public static class LotStars
    {
        /// <summary>
        /// The stars of a win whose peak (the most bays in use at once) was <paramref name="peak"/>. No win can have a peak
        /// below PeakPar, so such a peak is an engine fault: InvalidOperationException.
        /// </summary>
        public static WinStars Of(CapacityCount peak, CapacityCount peakPar)
        {
            int above = peak.Value - peakPar.Value;
            return above switch
            {
                < 0 => throw new InvalidOperationException("A win's peak " + peak.ToString() + " is below its PeakPar " + peakPar.ToString() + "."),
                0 => WinStars.Three,
                1 => WinStars.Two,
                _ => WinStars.One,
            };
        }
    }

    /// <summary>
    /// A level the bots play for its odds: the built level, its id, and the pack and slot that key its runs' Bot streams
    /// (a greybox form's level is keyed by the form's pack and its slot in the form).
    /// </summary>
    public sealed record LevelForOdds(PackId StreamPack, LevelIndex Slot, LevelId Id, BuiltLevel Built);

    /// <summary>
    /// One profile's runs on one level, counted the way the economy simulator (P14) reads them: the wins by their stars,
    /// the fails, and of the fails those with a near miss of Yes (the fail screen sells the spare) and those whose rewind
    /// reach is Winnable (it sells the rewind), each worked out with the phone's budget (<see cref="LotBudgets"/>), so a
    /// solve that runs out counts as the offer the game would not show. Build it with named arguments: the counts share
    /// one unit.
    /// </summary>
    public sealed record ProfileOdds
    {
        public ProfileOdds(BotProfile profile, int runs, int wonThreeStars, int wonTwoStars, int wonOneStar, int nearMissYes, int rewindWinnable)
        {
            int won = checked(wonThreeStars + wonTwoStars + wonOneStar);
            bool countsFit = runs > 0 && wonThreeStars >= 0 && wonTwoStars >= 0 && wonOneStar >= 0 && won <= runs;
            if (!countsFit)
            {
                throw new ArgumentException("The wins are counts of the runs.", nameof(runs));
            }

            int fails = runs - won;
            bool failCountsFit = nearMissYes >= 0 && nearMissYes <= fails && rewindWinnable >= 0 && rewindWinnable <= fails;
            if (!failCountsFit)
            {
                throw new ArgumentException("The near misses and the winnable rewinds are counts of the fails.", nameof(nearMissYes));
            }

            Profile = profile;
            Runs = runs;
            WonThreeStars = wonThreeStars;
            WonTwoStars = wonTwoStars;
            WonOneStar = wonOneStar;
            NearMissYes = nearMissYes;
            RewindWinnable = rewindWinnable;
        }

        public BotProfile Profile { get; }

        public int Runs { get; }

        public int WonThreeStars { get; }

        public int WonTwoStars { get; }

        public int WonOneStar { get; }

        public int NearMissYes { get; }

        public int RewindWinnable { get; }

        public int Won => WonThreeStars + WonTwoStars + WonOneStar;

        /// <summary>Every run that did not win failed: a Jam bot run ends Won or SlotsFull.</summary>
        public int Fails => Runs - Won;
    }

    /// <summary>One level's odds: its place in the pack (the player's level number, from 1), id, slot, kind, slack and each profile's runs.</summary>
    public sealed record LevelOdds(int Number, LevelId Id, LevelIndex Slot, LevelKind Kind, int Slack, ReadOnlyArray<ProfileOdds> Profiles);

    /// <summary>
    /// The bots' odds on a pack's levels, for the economy simulator (P14 item 3): Greedy, Planner1 and Planner3 play each
    /// level 200 times on sim's Bot streams (<see cref="LotSim"/>), so their wins are the runs sim reports. Expert is left
    /// out: it wins every run at three stars. Work is spread over (level, profile) pairs and gathered by index, so any
    /// number of workers gives the same odds. A run that breaks the engine's rules is an engine fault, named as sim names
    /// one: InvalidOperationException with the slot, the profile and the run.
    /// </summary>
    public static class LotOdds
    {
        /// <summary>The profiles whose odds are worked out, in the order the odds file lists them.</summary>
        public static ReadOnlyArray<BotProfile> Profiles { get; } = ReadOnlyArray.Of(LotBots.Greedy, LotBots.Planner1, LotBots.Planner3);

        /// <summary>A built pack's levels in play order: its built slots, keyed by the pack and the slot; rejected slots are left out, as in the pack.</summary>
        public static ReadOnlyArray<LevelForOdds> LevelsOf(SimBuild build)
        {
            var levels = new List<LevelForOdds>();
            for (int index = 0; index < build.Slots.Count; index++)
            {
                if (build.Builds[index] is BuildResult.Built built)
                {
                    levels.Add(new LevelForOdds(build.Pack, build.Slots[index], build.Ids[index], built.Level));
                }
            }

            return ReadOnlyArray.CopyOf(levels);
        }

        /// <summary>A greybox form's levels in play order, keyed by the form's pack and each level's slot in the form.</summary>
        public static ReadOnlyArray<LevelForOdds> LevelsOf(GreyboxBuild build, GreyboxForm form)
        {
            PackId formPack = build.FormPack(form);
            var levels = new List<LevelForOdds>();
            foreach (BuiltLevel built in build.LevelsOf(form))
            {
                var slot = new LevelIndex(levels.Count);
                LevelId id = LevelId.For(formPack, slot).TryGet(out LevelId found)
                    ? found
                    : throw new InvalidOperationException("The greybox build checked that its forms have room for their level ids.");
                levels.Add(new LevelForOdds(formPack, slot, id, built));
            }

            return ReadOnlyArray.CopyOf(levels);
        }

        /// <summary>Every level's odds, numbered from 1 in the order given.</summary>
        public static ReadOnlyArray<LevelOdds> Of(IReadOnlyList<LevelForOdds> levels, WorkerCount workers)
        {
            int profiles = Profiles.Count;
            var played = new ProfileOdds[levels.Count * profiles];
            LotSim.InParallel(played.Length, workers, index => played[index] = PlayProfile(levels[index / profiles], Profiles[index % profiles]));
            return ReadOnlyArray.CopyOf(levels.Select((level, index) => new LevelOdds(
                index + 1,
                level.Id,
                level.Slot,
                level.Built.Level.IsCoveredLevel ? LevelKind.Think : LevelKind.Plan,
                level.Built.Slack,
                ReadOnlyArray.CopyOf(played.Skip(index * profiles).Take(profiles)))));
        }

        /// <summary>One profile's 200 runs on a level, counted; an engine fault in a run is reported with its slot, profile and run.</summary>
        private static ProfileOdds PlayProfile(LevelForOdds level, BotProfile profile)
        {
            var stars = new int[(int)WinStars.Three + 1];
            int nearMissYes = 0;
            int rewindWinnable = 0;
            var solver = new LotPositionSolver(level.Built.Level);
            for (int run = 0; run < LotSim.RunsPerProfile; run++)
            {
                try
                {
                    BotRun<LotState, Exit, ExitRejection> played = LotSim.Played(
                        level.StreamPack, level.Slot, level.Built, profile, run, LotBots.PolicyFor(profile, level.Built));
                    if (played.EndReason == BotEndReason.Won)
                    {
                        stars[(int)StarsOf(level.Built, played)]++;
                        continue;
                    }

                    if (played.NearMissWith(solver, LotBudgets.NearMiss).TryGet(out NearMiss? nearMiss) && nearMiss is NearMiss.Yes)
                    {
                        nearMissYes++;
                    }

                    if (FailAnalysis.RewindReachOf(played.Attempt, solver, LotBudgets.RewindReach) == RewindReach.Winnable)
                    {
                        rewindWinnable++;
                    }
                }
                catch (InvalidOperationException fault)
                {
                    throw new InvalidOperationException(
                        "Slot " + level.Slot.ToString() + ", " + profile.Name + ", run " + run.ToString(System.Globalization.CultureInfo.InvariantCulture) + ": " + fault.Message,
                        fault);
                }
            }

            return new ProfileOdds(
                profile,
                runs: LotSim.RunsPerProfile,
                wonThreeStars: stars[(int)WinStars.Three],
                wonTwoStars: stars[(int)WinStars.Two],
                wonOneStar: stars[(int)WinStars.One],
                nearMissYes: nearMissYes,
                rewindWinnable: rewindWinnable);
        }

        /// <summary>The stars of a won run: its moves are a winning order, whose peak is counted as the brief counts it.</summary>
        private static WinStars StarsOf(BuiltLevel built, BotRun<LotState, Exit, ExitRejection> played)
        {
            var peak = new CapacityCount(LotSolver.PeakOf(built.Level, played.Steps.Select(step => step.Move).ToList()));
            return LotStars.Of(peak, built.PeakPar);
        }
    }
}
