using System;
using System.Collections.Generic;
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
    /// The levels of the packs a host embeds, by pack id and level id (P7): what the server judges records against. The
    /// packs are loaded before any record arrives (<see cref="LotPackLoader"/>), so a lookup never builds a level. Only a
    /// pack's current levels are served; its retired revisions are not yet.
    /// </summary>
    public sealed class PackedLotLevels : ILotLevelSource
    {
        // Only looked up, never enumerated.
        private readonly Dictionary<PackId, Dictionary<LevelId, LotLevel>> _packs = new Dictionary<PackId, Dictionary<LevelId, LotLevel>>();

        /// <summary>Refuses two packs of one pack id, so each lookup has one answer.</summary>
        public PackedLotLevels(params LotPack[] packs)
        {
            foreach (LotPack pack in packs)
            {
                var levels = new Dictionary<LevelId, LotLevel>();
                foreach (PackedLot level in pack.Levels)
                {
                    levels.Add(level.Level, level.Lot);
                }

                if (!_packs.TryAdd(pack.Pack, levels))
                {
                    throw new ArgumentException("Two packs have the pack id " + pack.Pack.Value + ".", nameof(packs));
                }
            }
        }

        public Option<LotLevel> Find(PackId pack, LevelId level) =>
            _packs.TryGetValue(pack, out Dictionary<LevelId, LotLevel>? levels) && levels.TryGetValue(level, out LotLevel? found)
                ? Option.Some(found)
                : Option.None<LotLevel>();
    }

    /// <summary>
    /// Every pack's campaign slots under one content plan, each built alone on demand by <see cref="LotPackBuilder"/>:
    /// "{packId}-{slot:0000}" names that slot's level, and a slot the builder rejects, or one past the plan's end, has
    /// none. A slot built alone differs from the pack's where the novelty gate refused a try. A slot with bot gates needs
    /// the bots, which the caller hands in. For tools and tests only: it accepts any pack id a record invents, and
    /// building a level runs the generator. Never register it where records come from players:
    /// <see cref="PackedLotLevels"/> is the server's source.
    /// </summary>
    public sealed class LotSlotLevels : ILotLevelSource
    {
        private readonly LotContentPlan _plan;
        private readonly ILotGateBots _bots;

        /// <summary>The plan's slots, for a plan without bot gates.</summary>
        public LotSlotLevels(LotContentPlan plan)
            : this(plan, NoGateBots.Instance)
        {
        }

        public LotSlotLevels(LotContentPlan plan, ILotGateBots bots)
        {
            _plan = plan;
            _bots = bots;
        }

        public Option<LotLevel> Find(PackId pack, LevelId level)
        {
            if (!SlotNamed(pack, level).TryGet(out LevelIndex slot) || !_plan.Holds(slot))
            {
                return Option.None<LotLevel>();
            }

            return LotPackBuilder.Build(pack, slot, _plan, NoveltyWindow.Empty, _bots) is BuildResult.Built built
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
