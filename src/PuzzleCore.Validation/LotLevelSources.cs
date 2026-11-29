using System.Globalization;
using PuzzleCore.Jam;
using PuzzleCore.Randomness;
using PuzzleCore.Records;

namespace PuzzleCore.Validation
{
    /// <summary>Where the validator finds Covered Lot's levels, by pack id and level id (TC13).</summary>
    public interface ILotLevelSource
    {
        /// <summary>The level of that id in the pack, or None when the source has none.</summary>
        Option<LotLevel> Find(PackId pack, LevelId level);
    }

    /// <summary>A level registered by its pack id and level id, outside the packs' slots (Q66).</summary>
    public sealed record HandMadeLotLevel(PackId Pack, LevelId Id, LotLevel Level);

    /// <summary>
    /// The hand-made levels the caller registers, such as the golden 6×6 board, which its records name
    /// golden-jam / six-by-six.
    /// </summary>
    public sealed class HandMadeLotLevels : ILotLevelSource
    {
        private readonly ReadOnlyArray<HandMadeLotLevel> _levels;

        public HandMadeLotLevels(params HandMadeLotLevel[] levels) => _levels = ReadOnlyArray.CopyOf(levels);

        public Option<LotLevel> Find(PackId pack, LevelId level)
        {
            foreach (HandMadeLotLevel registered in _levels)
            {
                if (registered.Pack == pack && registered.Id == level)
                {
                    return Option.Some(registered.Level);
                }
            }

            return Option.None<LotLevel>();
        }
    }

    /// <summary>
    /// Every pack's campaign slots, built on demand by <see cref="LotPackBuilder"/>: "{packId}-{slot:0000}" names that
    /// slot's level, and a slot the builder rejects has none. For tools and tests only, until P7's embedded packs: it
    /// accepts any pack id a record invents, and building a level runs the generator. Never register it where records
    /// come from players.
    /// </summary>
    public sealed class LotSlotLevels : ILotLevelSource
    {
        public Option<LotLevel> Find(PackId pack, LevelId level)
        {
            if (!SlotNamed(pack, level).TryGet(out LevelIndex slot))
            {
                return Option.None<LotLevel>();
            }

            return LotPackBuilder.Build(pack, slot) is BuildResult.Built built
                ? Option.Some(built.Level.Level)
                : Option.None<LotLevel>();
        }

        /// <summary>The slot the id names in the pack: None unless it is exactly the id LevelId.For gives that slot.</summary>
        private static Option<LevelIndex> SlotNamed(PackId pack, LevelId level)
        {
            string digits = level.Value.Substring(level.Value.LastIndexOf('-') + 1);
            bool isSlot = int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out int slot)
                && LevelId.For(pack, new LevelIndex(slot)) == Option.Some(level);
            return isSlot ? Option.Some(new LevelIndex(slot)) : Option.None<LevelIndex>();
        }
    }
}
