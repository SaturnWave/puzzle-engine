using System;
using System.Collections.Generic;
using System.Globalization;
using PuzzleCore.Randomness;
using PuzzleCore.Records;

namespace PuzzleCore.Packs
{
    /// <summary>A won level's stars, one to three, by the brief's rule. Closed set; the value is the count.</summary>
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
    /// A player's progress in one pack, as much of it as a pack map needs (Q120): the levels won, each with its stars; the
    /// place; and the won levels that left the map in an earlier update, kept for the player's stats. Every level before
    /// the place is open, won or not, as an update may add an unwon level behind the place. The game's save holds the rest
    /// (P15 items 3 and 9), and no gold: a map moves no gold.
    /// Refused: an empty pack id; a won level or a place that is not one of the pack's slots (<see cref="LevelId.For"/>); a
    /// place that is a won level; and a level listed twice, won or left. Build it with named arguments: the won levels and
    /// those that left the map are lists of one type.
    /// </summary>
    public sealed record PackProgress
    {
        public PackProgress(PackId pack, ReadOnlyArray<WonLevel> won, PackPlace place, ReadOnlyArray<WonLevel> leftTheMap)
        {
            if (pack == default)
            {
                throw new ArgumentException("Progress is in a pack.", nameof(pack));
            }

            if (place is null)
            {
                throw new ArgumentNullException(nameof(place));
            }

            Option<LevelId> next = place is PackPlace.At at ? Option.Some(at.Level) : Option.None<LevelId>();
            if (next.TryGet(out LevelId nextLevel) && !IsSlotOf(pack, nextLevel))
            {
                throw new ArgumentException("The place is one of the pack's slots.", nameof(place));
            }

            // Only looked up, never enumerated.
            var listed = new HashSet<LevelId>();
            foreach (WonLevel level in won)
            {
                if (!IsSlotOf(pack, level.Level))
                {
                    throw new ArgumentException("A won level is one of the pack's slots.", nameof(won));
                }

                if (!listed.Add(level.Level))
                {
                    throw new ArgumentException("A level is listed once.", nameof(won));
                }

                if (next == Option.Some(level.Level))
                {
                    throw new ArgumentException("The place is a level not yet won.", nameof(place));
                }
            }

            foreach (WonLevel level in leftTheMap)
            {
                if (!listed.Add(level.Level))
                {
                    throw new ArgumentException("A level is listed once.", nameof(leftTheMap));
                }
            }

            Pack = pack;
            Won = won;
            Place = place;
            LeftTheMap = leftTheMap;
        }

        public PackId Pack { get; }

        public ReadOnlyArray<WonLevel> Won { get; }

        public PackPlace Place { get; }

        /// <summary>Won levels of earlier versions whose slots the next version had no level at: in the player's stats, off the map.</summary>
        public ReadOnlyArray<WonLevel> LeftTheMap { get; }

        /// <summary>Whether the id is one of the pack's slots, "{packId}-{slot:0000}" as <see cref="LevelId.For"/> builds it.</summary>
        private static bool IsSlotOf(PackId pack, LevelId level)
        {
            string prefix = pack.Value + "-";
            string id = level.Value ?? string.Empty;
            return id.StartsWith(prefix, StringComparison.Ordinal)
                && int.TryParse(id.AsSpan(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out int slot)
                && LevelId.For(pack, new LevelIndex(slot)) == Option.Some(level);
        }
    }
}
