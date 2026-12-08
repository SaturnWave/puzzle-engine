using System;
using System.Collections.Generic;
using System.Linq;
using PuzzleCore.Json;
using PuzzleCore.Randomness;
using PuzzleCore.Records;

namespace PuzzleCore.Packs
{
    /// <summary>What an update does at one slot of a pack (Q120). Closed set.</summary>
    public enum SlotChange
    {
        /// <summary>Both versions have a level at the slot, under the same id: a win of it stays, and a replay plays the new version's board.</summary>
        Kept,

        /// <summary>Only the released version has a level at the slot: it leaves the map, and a win of it stays in the player's stats.</summary>
        Dropped,

        /// <summary>Only the new version has a level at the slot: behind the player's place it opens unwon and blocks nothing.</summary>
        Added,
    }

    /// <summary>One slot of a pack map and what the update does there. Refused: a change outside the closed set.</summary>
    public sealed record PackMapSlot
    {
        public PackMapSlot(LevelIndex slot, SlotChange change)
        {
            if (change is not (SlotChange.Kept or SlotChange.Dropped or SlotChange.Added))
            {
                throw new ArgumentOutOfRangeException(nameof(change), change, "Unknown slot change.");
            }

            Slot = slot;
            Change = change;
        }

        public LevelIndex Slot { get; }

        public SlotChange Change { get; }

        /// <summary>Whether the released version has a level at the slot.</summary>
        internal bool InReleased => Change != SlotChange.Added;

        /// <summary>Whether the new version has a level at the slot.</summary>
        internal bool InNew => Change != SlotChange.Dropped;
    }

    /// <summary>
    /// The map from a released version of a pack to its next version (Q120), which the pack writer writes beside the new
    /// version and the update ships: the game, the pack id, both versions, and each slot either version has a level at, in
    /// strictly ascending order, with what the update does there (<see cref="PackMapJson"/>). An update keeps the pack's id
    /// (Q155), so a slot's level keeps its id, "{packId}-{slot:0000}", in every version, while its board can change: the
    /// new version's <see cref="PackFile.Retired"/> keeps each board it replaces. The pack version rises by one with each
    /// update.
    /// The game applies a map to a player's progress at the first launch after the update (<see cref="ApplyTo"/>). Players
    /// skip updates, so every update ships every map since the first release, and the game applies them in order, from the
    /// version the save was played on, until the save is on the version the update ships. A save that no shipped map
    /// carries there is an error.
    /// Refused: an unknown game; an empty pack id; no released version; a new version that is not the released one plus
    /// one; slots out of strictly ascending order; and a slot too far on for a level id (<see cref="LevelId.For"/>). So
    /// <see cref="PackMapJson.Write"/> can write every map this constructor accepts. Build it with named arguments: both
    /// versions are of one type.
    /// </summary>
    public sealed record PackMap
    {
        public PackMap(GameKind game, PackId pack, PackVersion oldVersion, PackVersion newVersion, ReadOnlyArray<PackMapSlot> slots)
        {
            if (game is not (GameKind.Sort or GameKind.Jam))
            {
                throw new ArgumentOutOfRangeException(nameof(game), game, "Unknown game.");
            }

            foreach (PackMapHeaderProblem problem in HeaderProblems(pack, oldVersion, newVersion))
            {
                throw new ArgumentException(problem.Message, problem.Parameter);
            }

            foreach (PackMapProblem problem in SlotProblems(pack, slots))
            {
                throw new ArgumentException(problem.Message, nameof(slots));
            }

            Game = game;
            Pack = pack;
            OldVersion = oldVersion;
            NewVersion = newVersion;
            Slots = slots;
        }

        public GameKind Game { get; }

        /// <summary>The pack, whose id both versions share.</summary>
        public PackId Pack { get; }

        /// <summary>The released version: the version of the progress the map applies to.</summary>
        public PackVersion OldVersion { get; }

        public PackVersion NewVersion { get; }

        public ReadOnlyArray<PackMapSlot> Slots { get; }

        /// <summary>
        /// The map from <paramref name="released"/> to <paramref name="next"/>, slot by slot. Refused: two games, two pack ids,
        /// and what the constructor refuses (a version that is not the released one plus one).
        /// </summary>
        public static PackMap Between(PackFile released, PackFile next)
        {
            if (next.Game != released.Game)
            {
                throw new ArgumentException("Both versions of a pack are of one game.", nameof(next));
            }

            if (next.Pack != released.Pack)
            {
                throw new ArgumentException("An update keeps the pack's id.", nameof(next));
            }

            var slots = new List<PackMapSlot>();
            int oldIndex = 0;
            int newIndex = 0;
            while (oldIndex < released.Levels.Count && newIndex < next.Levels.Count)
            {
                LevelIndex oldSlot = released.Levels[oldIndex].Slot;
                LevelIndex newSlot = next.Levels[newIndex].Slot;
                if (oldSlot == newSlot)
                {
                    slots.Add(new PackMapSlot(oldSlot, SlotChange.Kept));
                    oldIndex++;
                    newIndex++;
                }
                else if (oldSlot.Value < newSlot.Value)
                {
                    slots.Add(new PackMapSlot(oldSlot, SlotChange.Dropped));
                    oldIndex++;
                }
                else
                {
                    slots.Add(new PackMapSlot(newSlot, SlotChange.Added));
                    newIndex++;
                }
            }

            for (; oldIndex < released.Levels.Count; oldIndex++)
            {
                slots.Add(new PackMapSlot(released.Levels[oldIndex].Slot, SlotChange.Dropped));
            }

            for (; newIndex < next.Levels.Count; newIndex++)
            {
                slots.Add(new PackMapSlot(next.Levels[newIndex].Slot, SlotChange.Added));
            }

            return new PackMap(
                released.Game,
                released.Pack,
                oldVersion: released.PackVersion,
                newVersion: next.PackVersion,
                slots: ReadOnlyArray.CopyOf(slots));
        }

        /// <summary>
        /// The player's progress on the released version carried to the new one, slot by slot (Q120):
        /// <list type="bullet">
        /// <item>a won level whose slot keeps its level stays won, with its stars, and a replay plays the new version's
        /// board;</item>
        /// <item>a won level whose slot loses its level leaves the map and stays in the player's stats
        /// (<see cref="PackProgress.LeftTheMap"/>); if a later version gives the slot a level again, the win comes back
        /// with its stars;</item>
        /// <item>the place keeps its slot, or moves on to the next slot the new version has a level at, so the levels the
        /// player has not reached take the new boards, and a level the new version adds behind the place opens unwon and
        /// blocks nothing; a finished player's place moves to the first level added past both the released version's last
        /// level and every win, if any;</item>
        /// <item>the visible numbers are the places in the new version's levels, from 1, so they have no gaps;</item>
        /// <item>gold is not the map's: nothing is paid again or taken back.</item>
        /// </list>
        /// The won levels, and those off the map, come out in slot order. <see cref="PackMapResult.OtherPack"/>,
        /// <see cref="PackMapResult.EarlierVersion"/> or <see cref="PackMapResult.LaterVersion"/> when the progress is not
        /// on the map's released version; <see cref="PackMapResult.Refused"/> when the released version cannot hold it.
        /// </summary>
        public PackMapResult ApplyTo(PackProgress progress)
        {
            if (progress.Pack != Pack)
            {
                return new PackMapResult.OtherPack();
            }

            if (progress.Version != OldVersion)
            {
                return progress.Version.Value < OldVersion.Value
                    ? new PackMapResult.EarlierVersion()
                    : new PackMapResult.LaterVersion();
            }

            Dictionary<int, SlotChange> changes = ChangesBySlot();
            if (RefusalOf(progress, changes).TryGet(out PackMapResult.Refused? refusal))
            {
                return refusal;
            }

            // Every id is one of the pack's slots and is listed once (PackProgress), so the slots order the wins fully.
            var won = new List<WonLevel>();
            var left = new List<WonLevel>();
            foreach (WonLevel level in progress.Won.Concat(progress.LeftTheMap).OrderBy(level => SlotOf(level.Level).Value))
            {
                if (changes.TryGetValue(SlotOf(level.Level).Value, out SlotChange change) && change != SlotChange.Dropped)
                {
                    won.Add(level);
                }
                else
                {
                    left.Add(level);
                }
            }

            return new PackMapResult.Applied(new PackProgress(
                Pack,
                NewVersion,
                won: ReadOnlyArray.CopyOf(won),
                place: FirstNewLevelFrom(PlaceSlotOf(progress)),
                leftTheMap: ReadOnlyArray.CopyOf(left)));
        }

        /// <summary>Every header part that breaks the rules above; the constructor refuses at the first one.</summary>
        internal static IEnumerable<PackMapHeaderProblem> HeaderProblems(PackId pack, PackVersion oldVersion, PackVersion newVersion)
        {
            if (pack == default)
            {
                yield return new PackMapHeaderProblem(nameof(pack), "packId", "a map has its pack's id");
            }

            if (oldVersion == default)
            {
                yield return new PackMapHeaderProblem(nameof(oldVersion), "oldPackVersion", "a map has its released version");
            }

            if (newVersion.Value != (long)oldVersion.Value + 1)
            {
                yield return new PackMapHeaderProblem(nameof(newVersion), "newPackVersion", "the new version is the released one plus one");
            }
        }

        /// <summary>Every slot that breaks the rules above, with its index; the constructor refuses at the first one.</summary>
        internal static IEnumerable<PackMapProblem> SlotProblems(PackId pack, ReadOnlyArray<PackMapSlot> slots)
        {
            for (int index = 0; index < slots.Count; index++)
            {
                LevelIndex slot = slots[index].Slot;
                if (index > 0 && slot.Value <= slots[index - 1].Slot.Value)
                {
                    yield return new PackMapProblem(index, "slot", "slots must be in strictly ascending order");
                }

                if (!LevelId.For(pack, slot).HasValue)
                {
                    yield return new PackMapProblem(index, "slot", "a slot's level id, {packId}-{slot:0000}, has at most 64 characters");
                }
            }
        }

        /// <summary>
        /// The first part of the progress the released version cannot hold, in this order: a place it has no level at; a
        /// won level it has no level at, or one at or past the place, which only a win reaches (Q126); and a level listed
        /// as off the map that it has a level at, or one at or past the place.
        /// </summary>
        private Option<PackMapResult.Refused> RefusalOf(PackProgress progress, Dictionary<int, SlotChange> changes)
        {
            bool InReleased(LevelId level) => changes.TryGetValue(SlotOf(level).Value, out SlotChange change) && change != SlotChange.Added;

            if (progress.Place is PackPlace.At at && !InReleased(at.Level))
            {
                return Option.Some(new PackMapResult.Refused(at.Level, PackMapRefusal.NotInTheReleasedVersion));
            }

            long placeSlot = PlaceSlotOf(progress);
            foreach (WonLevel level in progress.Won)
            {
                if (!InReleased(level.Level))
                {
                    return Option.Some(new PackMapResult.Refused(level.Level, PackMapRefusal.NotInTheReleasedVersion));
                }

                if (SlotOf(level.Level).Value >= placeSlot)
                {
                    return Option.Some(new PackMapResult.Refused(level.Level, PackMapRefusal.WonAtOrPastThePlace));
                }
            }

            foreach (WonLevel level in progress.LeftTheMap)
            {
                if (InReleased(level.Level))
                {
                    return Option.Some(new PackMapResult.Refused(level.Level, PackMapRefusal.LeftTheMapButInTheReleasedVersion));
                }

                if (SlotOf(level.Level).Value >= placeSlot)
                {
                    return Option.Some(new PackMapResult.Refused(level.Level, PackMapRefusal.WonAtOrPastThePlace));
                }
            }

            return Option.None<PackMapResult.Refused>();
        }

        /// <summary>What the update does at each slot either version has a level at, by slot; only looked up, never enumerated.</summary>
        private Dictionary<int, SlotChange> ChangesBySlot()
        {
            var changes = new Dictionary<int, SlotChange>();
            foreach (PackMapSlot slot in Slots)
            {
                changes.Add(slot.Slot.Value, slot.Change);
            }

            return changes;
        }

        /// <summary>
        /// The slot of the player's place: the place's own; or, for a finished player, the slot just past both the released
        /// version's last level and every win (0 when there is neither). A win off the map can be past that last level, as
        /// an earlier update may have dropped the levels at the end. Every win is at a slot before it.
        /// </summary>
        private long PlaceSlotOf(PackProgress progress) => progress.Place switch
        {
            PackPlace.At at => SlotOf(at.Level).Value,
            PackPlace.Finished => Math.Max(PastTheReleasedLevels(), PastEveryWin(progress)),
            _ => throw new InvalidOperationException("PackPlace is a closed set."),
        };

        private long PastTheReleasedLevels()
        {
            for (int index = Slots.Count - 1; index >= 0; index--)
            {
                if (Slots[index].InReleased)
                {
                    return Slots[index].Slot.Value + 1L;
                }
            }

            return 0;
        }

        private long PastEveryWin(PackProgress progress) =>
            progress.Won.Concat(progress.LeftTheMap).Select(level => SlotOf(level.Level).Value + 1L).DefaultIfEmpty(0L).Max();

        /// <summary>The new version's first level at or after the slot, or finished when it has none there.</summary>
        private PackPlace FirstNewLevelFrom(long slot)
        {
            foreach (PackMapSlot entry in Slots)
            {
                if (entry.InNew && entry.Slot.Value >= slot)
                {
                    return new PackPlace.At(LevelAt(entry.Slot));
                }
            }

            return new PackPlace.Finished();
        }

        /// <summary>The slot of a level of progress in this pack: PackProgress takes only the pack's slot ids.</summary>
        private LevelIndex SlotOf(LevelId level) =>
            level.SlotIn(Pack).TryGet(out LevelIndex slot) ? slot : throw new InvalidOperationException("Progress names only its pack's slots.");

        /// <summary>The level id of one of the map's slots: the constructor takes only slots that have one.</summary>
        private LevelId LevelAt(LevelIndex slot) =>
            LevelId.For(Pack, slot).TryGet(out LevelId level) ? level : throw new InvalidOperationException("A map's slots have level ids.");
    }

    /// <summary>A header part that breaks a map's rules: the constructor's parameter, the file's field and why.</summary>
    internal sealed record PackMapHeaderProblem(string Parameter, string Field, string Message);

    /// <summary>A slot that breaks a map's rules: its index in the slots, the field and why.</summary>
    internal sealed record PackMapProblem(int Index, string Field, string Message);

    /// <summary>Why a map refuses a player's progress (<see cref="PackMap.ApplyTo"/>). Closed set.</summary>
    public enum PackMapRefusal
    {
        /// <summary>A won level or the place is at a slot where the released version has no level.</summary>
        NotInTheReleasedVersion,

        /// <summary>A won level, on the map or off it, is at or past the player's place, which only a win reaches (Q126).</summary>
        WonAtOrPastThePlace,

        /// <summary>A level listed as off the map is at a slot where the released version has a level.</summary>
        LeftTheMapButInTheReleasedVersion,
    }

    /// <summary>Applied(progress on the new version), OtherPack, EarlierVersion, LaterVersion, or Refused(the level and why).</summary>
    public abstract record PackMapResult
    {
        private PackMapResult()
        {
        }

        public sealed record Applied(PackProgress Progress) : PackMapResult;

        /// <summary>The progress is in another pack.</summary>
        public sealed record OtherPack : PackMapResult;

        /// <summary>The progress is on a version before the map's released one: the maps before this one apply first.</summary>
        public sealed record EarlierVersion : PackMapResult;

        /// <summary>The progress is on the map's new version or a later one: the map has already carried it.</summary>
        public sealed record LaterVersion : PackMapResult;

        /// <summary>The progress cannot be carried on: the first level that stops it, and why.</summary>
        public sealed record Refused(LevelId Level, PackMapRefusal Reason) : PackMapResult;
    }

    /// <summary>Read(map), UnsupportedVersion, or Invalid(problems with their JSON paths).</summary>
    public abstract record PackMapReadResult
    {
        private PackMapReadResult()
        {
        }

        public sealed record Read(PackMap Map) : PackMapReadResult;

        /// <summary>The format version is not one this reader knows.</summary>
        public sealed record UnsupportedVersion : PackMapReadResult;

        public sealed record Invalid(ReadOnlyArray<FileProblem> Problems) : PackMapReadResult;
    }
}
