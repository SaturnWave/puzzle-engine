using System;
using System.Collections.Generic;
using PuzzleCore.Json;
using PuzzleCore.Randomness;
using PuzzleCore.Records;

namespace PuzzleCore.Packs
{
    /// <summary>
    /// One slot of a pack map (Q120) and the level each version of the pack has there: <see cref="Mapped"/> when both
    /// versions have one, <see cref="Dropped"/> when only the released version has, <see cref="Added"/> when only the new one
    /// has.
    /// </summary>
    public abstract record PackMapSlot
    {
        private PackMapSlot(LevelIndex slot) => Slot = slot;

        public LevelIndex Slot { get; }

        /// <summary>The released version's level at the slot, if it has one.</summary>
        internal Option<LevelId> OldLevelIfAny => this switch
        {
            Mapped mapped => Option.Some(mapped.OldLevel),
            Dropped dropped => Option.Some(dropped.OldLevel),
            _ => Option.None<LevelId>(),
        };

        /// <summary>The new version's level at the slot, if it has one.</summary>
        internal Option<LevelId> NewLevelIfAny => this switch
        {
            Mapped mapped => Option.Some(mapped.NewLevel),
            Added added => Option.Some(added.NewLevel),
            _ => Option.None<LevelId>(),
        };

        /// <summary>Both versions have a level at the slot: the player's result on the old level carries over to the new one.</summary>
        public sealed record Mapped : PackMapSlot
        {
            public Mapped(LevelIndex slot, LevelId oldLevel, LevelId newLevel)
                : base(slot)
            {
                OldLevel = oldLevel;
                NewLevel = newLevel;
            }

            public LevelId OldLevel { get; }

            public LevelId NewLevel { get; }
        }

        /// <summary>Only the released version has a level at the slot: it leaves the map, and a win of it stays in the player's stats.</summary>
        public sealed record Dropped : PackMapSlot
        {
            public Dropped(LevelIndex slot, LevelId oldLevel)
                : base(slot) => OldLevel = oldLevel;

            public LevelId OldLevel { get; }
        }

        /// <summary>Only the new version has a level at the slot: behind the player's place it opens unwon and blocks nothing.</summary>
        public sealed record Added : PackMapSlot
        {
            public Added(LevelIndex slot, LevelId newLevel)
                : base(slot) => NewLevel = newLevel;

            public LevelId NewLevel { get; }
        }
    }

    /// <summary>
    /// The map from a released pack to its next version (Q120), which the pack writer writes beside the new pack and the
    /// update ships: the game, both versions' pack ids and pack versions, and each slot either version has a level at, in
    /// strictly ascending order, with its level in each (<see cref="PackMapJson"/>). A changed pack gets a new pack id,
    /// so every level id changes, and the map names each one. The game applies it to a player's progress once, at the first
    /// launch after the update (<see cref="ApplyTo"/>).
    /// Refused: an unknown game; an empty pack id; the same pack id for both versions; a new version not above the released
    /// one; slots out of strictly ascending order; and a level id that is not its slot's in its pack (<see cref="LevelId.For"/>).
    /// So <see cref="PackMapJson.Write"/> can write every map this constructor accepts. Build it with named arguments: both
    /// versions' ids and versions are of one type.
    /// </summary>
    public sealed record PackMap
    {
        private const string SlotIdRule = "a level's id is its pack id and its slot: {packId}-{slot:0000}";

        public PackMap(GameKind game, PackId oldPack, PackVersion oldVersion, PackId newPack, PackVersion newVersion, ReadOnlyArray<PackMapSlot> slots)
        {
            if (game is not (GameKind.Sort or GameKind.Jam))
            {
                throw new ArgumentOutOfRangeException(nameof(game), game, "Unknown game.");
            }

            if (oldPack == default)
            {
                throw new ArgumentException("A map has the released version's pack id.", nameof(oldPack));
            }

            if (newPack == default)
            {
                throw new ArgumentException("A map has the new version's pack id.", nameof(newPack));
            }

            if (newPack == oldPack)
            {
                throw new ArgumentException("A changed pack gets a new pack id.", nameof(newPack));
            }

            if (oldVersion == default)
            {
                throw new ArgumentException("A map has the released version's pack version.", nameof(oldVersion));
            }

            if (newVersion == default || newVersion.Value <= oldVersion.Value)
            {
                throw new ArgumentException("The new version is above the released one.", nameof(newVersion));
            }

            foreach (PackMapProblem problem in SlotProblems(oldPack, newPack, slots))
            {
                throw new ArgumentException(problem.Message, nameof(slots));
            }

            Game = game;
            OldPack = oldPack;
            OldVersion = oldVersion;
            NewPack = newPack;
            NewVersion = newVersion;
            Slots = slots;
        }

        public GameKind Game { get; }

        /// <summary>The released version's pack id: the pack of the progress the map applies to.</summary>
        public PackId OldPack { get; }

        public PackVersion OldVersion { get; }

        public PackId NewPack { get; }

        public PackVersion NewVersion { get; }

        public ReadOnlyArray<PackMapSlot> Slots { get; }

        /// <summary>
        /// The map from <paramref name="released"/> to <paramref name="next"/>, slot by slot. Refused: two games, and what the
        /// constructor refuses (the same pack id, a version not above the released one).
        /// </summary>
        public static PackMap Between(PackFile released, PackFile next)
        {
            if (next.Game != released.Game)
            {
                throw new ArgumentException("Both versions of a pack are of one game.", nameof(next));
            }

            var slots = new List<PackMapSlot>();
            int oldIndex = 0;
            int newIndex = 0;
            while (oldIndex < released.Levels.Count && newIndex < next.Levels.Count)
            {
                PackLevel oldLevel = released.Levels[oldIndex];
                PackLevel newLevel = next.Levels[newIndex];
                if (oldLevel.Slot == newLevel.Slot)
                {
                    slots.Add(new PackMapSlot.Mapped(oldLevel.Slot, oldLevel.Level, newLevel.Level));
                    oldIndex++;
                    newIndex++;
                }
                else if (oldLevel.Slot.Value < newLevel.Slot.Value)
                {
                    slots.Add(new PackMapSlot.Dropped(oldLevel.Slot, oldLevel.Level));
                    oldIndex++;
                }
                else
                {
                    slots.Add(new PackMapSlot.Added(newLevel.Slot, newLevel.Level));
                    newIndex++;
                }
            }

            for (; oldIndex < released.Levels.Count; oldIndex++)
            {
                slots.Add(new PackMapSlot.Dropped(released.Levels[oldIndex].Slot, released.Levels[oldIndex].Level));
            }

            for (; newIndex < next.Levels.Count; newIndex++)
            {
                slots.Add(new PackMapSlot.Added(next.Levels[newIndex].Slot, next.Levels[newIndex].Level));
            }

            return new PackMap(
                released.Game,
                oldPack: released.Pack,
                oldVersion: released.PackVersion,
                newPack: next.Pack,
                newVersion: next.PackVersion,
                slots: ReadOnlyArray.CopyOf(slots));
        }

        /// <summary>
        /// The player's progress in the released version carried to the new one, slot by slot (Q120):
        /// <list type="bullet">
        /// <item>a won level stays won, with its stars, under the new level's id, so a replay plays the new board;</item>
        /// <item>a won level whose slot has no new level leaves the map and stays in the player's stats (<see cref="PackProgress.LeftTheMap"/>);</item>
        /// <item>the place keeps its slot, or moves on to the next slot the new version has a level at, so the levels the
        /// player has not reached take the new boards, and a level the new version adds behind the place opens unwon and
        /// blocks nothing; a finished player's place moves to the first level added past the released version's last, if
        /// any;</item>
        /// <item>the visible numbers are the places in the new version's levels, from 1, so they have no gaps;</item>
        /// <item>gold is not the map's: nothing is paid again or taken back.</item>
        /// </list>
        /// Its won levels come out in slot order. <see cref="PackMapResult.OtherPack"/> when the progress is in another pack,
        /// as it is once the map has been applied; <see cref="PackMapResult.Refused"/> when it names a level the released
        /// version does not have, or a win at or past its place, which only a win reaches (Q126).
        /// </summary>
        public PackMapResult ApplyTo(PackProgress progress)
        {
            if (progress.Pack != OldPack)
            {
                return new PackMapResult.OtherPack();
            }

            // Each old level's index in Slots; only looked up, never enumerated.
            var slotOf = new Dictionary<LevelId, int>();
            for (int index = 0; index < Slots.Count; index++)
            {
                if (Slots[index].OldLevelIfAny.TryGet(out LevelId oldLevel))
                {
                    slotOf.Add(oldLevel, index);
                }
            }

            int place;
            switch (progress.Place)
            {
                case PackPlace.At at:
                    if (!slotOf.TryGetValue(at.Level, out place))
                    {
                        return new PackMapResult.Refused(at.Level, PackMapRefusal.NotInTheReleasedPack);
                    }

                    break;
                case PackPlace.Finished:
                    place = AfterTheLastOldLevel();
                    break;
                default:
                    throw new InvalidOperationException("PackPlace is a closed set.");
            }

            // The stars of each won level by its index in Slots; only looked up, never enumerated.
            var starsAt = new Dictionary<int, LevelStars>();
            foreach (WonLevel level in progress.Won)
            {
                if (!slotOf.TryGetValue(level.Level, out int index))
                {
                    return new PackMapResult.Refused(level.Level, PackMapRefusal.NotInTheReleasedPack);
                }

                if (index >= place)
                {
                    return new PackMapResult.Refused(level.Level, PackMapRefusal.WonAtOrPastThePlace);
                }

                starsAt.Add(index, level.Stars);
            }

            var won = new List<WonLevel>();
            var left = new List<WonLevel>(progress.LeftTheMap);
            for (int index = 0; index < place; index++)
            {
                if (!starsAt.TryGetValue(index, out LevelStars stars))
                {
                    continue;
                }

                switch (Slots[index])
                {
                    case PackMapSlot.Mapped mapped:
                        won.Add(new WonLevel(mapped.NewLevel, stars));
                        break;
                    case PackMapSlot.Dropped dropped:
                        left.Add(new WonLevel(dropped.OldLevel, stars));
                        break;
                    default:
                        throw new InvalidOperationException("Only a slot with an old level holds a win.");
                }
            }

            return new PackMapResult.Applied(new PackProgress(
                NewPack,
                won: ReadOnlyArray.CopyOf(won),
                place: FirstNewLevelFrom(place),
                leftTheMap: ReadOnlyArray.CopyOf(left)));
        }

        /// <summary>Every slot that breaks the rules above, with its index; the constructor refuses at the first one.</summary>
        internal static IEnumerable<PackMapProblem> SlotProblems(PackId oldPack, PackId newPack, ReadOnlyArray<PackMapSlot> slots)
        {
            for (int index = 0; index < slots.Count; index++)
            {
                PackMapSlot slot = slots[index];
                if (index > 0 && slot.Slot.Value <= slots[index - 1].Slot.Value)
                {
                    yield return new PackMapProblem(index, "slot", "slots must be in strictly ascending order");
                }

                if (slot.OldLevelIfAny.TryGet(out LevelId oldLevel) && LevelId.For(oldPack, slot.Slot) != Option.Some(oldLevel))
                {
                    yield return new PackMapProblem(index, "oldLevelId", SlotIdRule);
                }

                if (slot.NewLevelIfAny.TryGet(out LevelId newLevel) && LevelId.For(newPack, slot.Slot) != Option.Some(newLevel))
                {
                    yield return new PackMapProblem(index, "newLevelId", SlotIdRule);
                }
            }
        }

        /// <summary>The index in <see cref="Slots"/> just past the released version's last level: 0 when it has none.</summary>
        private int AfterTheLastOldLevel()
        {
            for (int index = Slots.Count - 1; index >= 0; index--)
            {
                if (Slots[index].OldLevelIfAny.HasValue)
                {
                    return index + 1;
                }
            }

            return 0;
        }

        /// <summary>The new version's first level at or after the index in <see cref="Slots"/>, or finished when it has none there.</summary>
        private PackPlace FirstNewLevelFrom(int start)
        {
            for (int index = start; index < Slots.Count; index++)
            {
                if (Slots[index].NewLevelIfAny.TryGet(out LevelId newLevel))
                {
                    return new PackPlace.At(newLevel);
                }
            }

            return new PackPlace.Finished();
        }
    }

    /// <summary>A slot that breaks a map's rules: its index in the slots, the field and why.</summary>
    internal sealed record PackMapProblem(int Index, string Field, string Message);

    /// <summary>Why a map refuses a player's progress (<see cref="PackMap.ApplyTo"/>). Closed set.</summary>
    public enum PackMapRefusal
    {
        /// <summary>A won level or the place is not a level of the released version.</summary>
        NotInTheReleasedPack,

        /// <summary>A won level is at or past the player's place, which only a win reaches (Q126).</summary>
        WonAtOrPastThePlace,
    }

    /// <summary>Applied(progress in the new version), OtherPack, or Refused(the level and why).</summary>
    public abstract record PackMapResult
    {
        private PackMapResult()
        {
        }

        public sealed record Applied(PackProgress Progress) : PackMapResult;

        /// <summary>The progress is not in the map's released version: another pack, or one the map has already carried on.</summary>
        public sealed record OtherPack : PackMapResult;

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
