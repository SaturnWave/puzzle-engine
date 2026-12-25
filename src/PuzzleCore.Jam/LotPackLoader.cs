using System;
using System.Collections.Generic;
using System.Linq;
using PuzzleCore.Packs;
using PuzzleCore.Randomness;
using PuzzleCore.Records;

namespace PuzzleCore.Jam
{
    /// <summary>A level of Covered Lot's pack, loaded from its text.</summary>
    public sealed record PackedLot(LevelId Level, LevelIndex Slot, LotLevel Lot);

    /// <summary>
    /// Covered Lot's pack with every level loaded, in slot order, and every board that an update has replaced or dropped
    /// (<see cref="PackFile.Retired"/>). Nobody is given one of those to play any more, but records of them are still judged.
    /// Build it with named arguments: both are lists of one type.
    /// </summary>
    public sealed record LotPack(PackId Pack, ReadOnlyArray<PackedLot> Levels, ReadOnlyArray<PackedLot> Retired);

    /// <summary>Why a pack is not one this engine can play. Closed set; new problems are added at the end.</summary>
    public enum LotPackProblem
    {
        NotAJamPack,
        UnsupportedRulesVersion,

        /// <summary>A level's text is not pc-lot.</summary>
        UnreadableText,

        /// <summary>A level's text reads, but <see cref="LotLoader"/> refuses the level.</summary>
        RefusedByLoader,

        /// <summary>A level's text is not the canonical text of its level (<see cref="LotText.Write"/>).</summary>
        TextNotCanonical,
    }

    public abstract record LotPackLoadResult
    {
        private LotPackLoadResult()
        {
        }

        public sealed record Loaded(LotPack Pack) : LotPackLoadResult;

        /// <summary>The problem, and the level it is in when it is a level's.</summary>
        public sealed record Rejected(LotPackProblem Problem, Option<LevelId> Level) : LotPackLoadResult;
    }

    /// <summary>
    /// Loads a pack's levels and its retired boards (<see cref="PackFile"/>). The pack must be Jam's and of this engine's
    /// rules version, and each text canonical pc-lot that passes <see cref="LotLoader"/>. The first problem stops the load,
    /// with the levels before the retired boards.
    /// </summary>
    public static class LotPackLoader
    {
        public static LotPackLoadResult Load(PackFile file)
        {
            if (file.Game != GameKind.Jam)
            {
                return Rejected(LotPackProblem.NotAJamPack);
            }

            if (file.RulesVersion != LotText.RulesVersion)
            {
                return Rejected(LotPackProblem.UnsupportedRulesVersion);
            }

            var boards = new List<PackedLot>();
            foreach (PackLevel level in file.Levels.Concat(file.Retired))
            {
                switch (LoadText(level.Text))
                {
                    case LevelLoad.Loaded loaded:
                        boards.Add(new PackedLot(level.Level, level.Slot, loaded.Level));
                        break;
                    case LevelLoad.Refused refused:
                        return new LotPackLoadResult.Rejected(refused.Problem, Option.Some(level.Level));
                    default:
                        throw new InvalidOperationException("LevelLoad is a closed set.");
                }
            }

            return new LotPackLoadResult.Loaded(new LotPack(
                file.Pack,
                Levels: ReadOnlyArray.CopyOf(boards.Take(file.Levels.Count)),
                Retired: ReadOnlyArray.CopyOf(boards.Skip(file.Levels.Count))));
        }

        private static LevelLoad LoadText(string text)
        {
            if (!(LotText.Read(text) is LotTextResult.Read read))
            {
                return new LevelLoad.Refused(LotPackProblem.UnreadableText);
            }

            if (!(LotLoader.Load(read.Definition) is LoadResult.Loaded loaded))
            {
                return new LevelLoad.Refused(LotPackProblem.RefusedByLoader);
            }

            return string.Equals(LotText.Write(loaded.Level), text, StringComparison.Ordinal)
                ? new LevelLoad.Loaded(loaded.Level)
                : new LevelLoad.Refused(LotPackProblem.TextNotCanonical);
        }

        private static LotPackLoadResult Rejected(LotPackProblem problem) => new LotPackLoadResult.Rejected(problem, Option.None<LevelId>());

        private abstract record LevelLoad
        {
            private LevelLoad()
            {
            }

            public sealed record Loaded(LotLevel Level) : LevelLoad;

            public sealed record Refused(LotPackProblem Problem) : LevelLoad;
        }
    }
}
