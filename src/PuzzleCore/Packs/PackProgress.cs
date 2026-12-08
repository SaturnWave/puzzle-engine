using System;
using System.Collections.Generic;
using PuzzleCore.Randomness;
using PuzzleCore.Records;

namespace PuzzleCore.Packs
{
    /// <summary>
    /// A won level's stars, one to three, as the brief's rule gives them (LotStars.Of in PuzzleCore.Gen). Closed set; the
    /// value is the count. Gen's odds code still has its own enum of the same set, WinStars, which LotStars.Of returns; it
    /// takes this type the next time that code changes.
    /// </summary>
    public enum LevelStars
    {
        One = 1,
        Two = 2,
        Three = 3,
    }

    /// <summary>A level the player has won, with the most stars its wins have earned. Refused: a level with no id, and stars outside one to three.</summary>
    public sealed record WonLevel
    {
        public WonLevel(LevelId level, LevelStars stars)
        {
            if (level == default)
            {
                throw new ArgumentException("A won level has an id.", nameof(level));
            }

            if (stars is not (LevelStars.One or LevelStars.Two or LevelStars.Three))
            {
                throw new ArgumentOutOfRangeException(nameof(stars), stars, "A won level has one to three stars.");
            }

            Level = level;
            Stars = stars;
        }

        public LevelId Level { get; }

        public LevelStars Stars { get; }

        /// <summary>The level after a replay that earned <paramref name="stars"/>: its stars change only if the replay beats them (Q120).</summary>
        public WonLevel AfterReplay(LevelStars stars)
        {
            var replay = new WonLevel(Level, stars);
            return replay.Stars > Stars ? replay : this;
        }
    }

    /// <summary>The player's place in a pack's campaign, where only a win opens the next level (Q126).</summary>
    public abstract record PackPlace
    {
        private PackPlace()
        {
        }

        /// <summary>At a level not yet won: the level the campaign plays next.</summary>
        public sealed record At(LevelId Level) : PackPlace;

        /// <summary>Past the pack's last level: every level is open, and none is next (Q118's end state).</summary>
        public sealed record Finished : PackPlace;
    }

    /// <summary>
    /// A player's progress in one pack, as much of it as a pack map needs (Q120): the version of the pack it was played on,
    /// which the save records because an update keeps the pack's id (Q155); the levels won, each with its stars; the place;
    /// and the won levels whose slots an update left without a level, kept for the player's stats. Every level before the
    /// place is open, won or not, as an update may add an unwon level behind the place. The game's save holds the rest
    /// (P15 items 3 and 9), and no gold: a map moves no gold.
    /// Refused: an empty pack id; no version; a place, a won level or a level off the map that is not one of the pack's
    /// slots (<see cref="LevelId.SlotIn"/>); a level listed twice, won or off the map; and a place that is a listed level.
    /// Build it with named arguments: the won levels and those off the map are lists of one type.
    /// </summary>
    public sealed record PackProgress
    {
        public PackProgress(PackId pack, PackVersion version, ReadOnlyArray<WonLevel> won, PackPlace place, ReadOnlyArray<WonLevel> leftTheMap)
        {
            if (pack == default)
            {
                throw new ArgumentException("Progress is in a pack.", nameof(pack));
            }

            if (version == default)
            {
                throw new ArgumentException("Progress is on a version of its pack.", nameof(version));
            }

            if (place is null)
            {
                throw new ArgumentNullException(nameof(place));
            }

            Option<LevelId> placeLevel = place is PackPlace.At at ? Option.Some(at.Level) : Option.None<LevelId>();
            if (placeLevel.TryGet(out LevelId next) && !next.SlotIn(pack).HasValue)
            {
                throw new ArgumentException("The place is one of the pack's slots.", nameof(place));
            }

            // Only looked up, never enumerated.
            var listed = new HashSet<LevelId>();
            AddEachOnce(pack, won, listed, nameof(won));
            AddEachOnce(pack, leftTheMap, listed, nameof(leftTheMap));
            if (placeLevel.TryGet(out LevelId placed) && listed.Contains(placed))
            {
                throw new ArgumentException("The place is a level not yet won.", nameof(place));
            }

            Pack = pack;
            Version = version;
            Won = won;
            Place = place;
            LeftTheMap = leftTheMap;
        }

        public PackId Pack { get; }

        /// <summary>The version of the pack the progress was played on: a map applies only to its released version.</summary>
        public PackVersion Version { get; }

        public ReadOnlyArray<WonLevel> Won { get; }

        public PackPlace Place { get; }

        /// <summary>Won levels whose slots an update left without a level: in the player's stats, off the map.</summary>
        public ReadOnlyArray<WonLevel> LeftTheMap { get; }

        /// <summary>Adds each level to <paramref name="listed"/>. Refused: a level that is not one of the pack's slots, and one already listed.</summary>
        private static void AddEachOnce(PackId pack, ReadOnlyArray<WonLevel> levels, HashSet<LevelId> listed, string list)
        {
            foreach (WonLevel level in levels)
            {
                if (!level.Level.SlotIn(pack).HasValue)
                {
                    throw new ArgumentException("A listed level is one of the pack's slots.", list);
                }

                if (!listed.Add(level.Level))
                {
                    throw new ArgumentException("A level is listed once.", list);
                }
            }
        }
    }
}
