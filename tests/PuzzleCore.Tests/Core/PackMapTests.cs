using System;
using System.Globalization;
using System.Linq;
using PuzzleCore.Packs;
using PuzzleCore.Randomness;
using PuzzleCore.Records;
using Xunit;

namespace PuzzleCore.Tests.Core
{
    /// <summary>
    /// A pack map built from two versions of one pack and applied to a player's progress (Q120, Q155), rule by rule. The
    /// pack is "lot"; the released version is 1 and the new one 2 unless a test says otherwise, and each test lists the
    /// slots each version has a level at. A slot's level has the same id in every version, while its board differs from
    /// version to version. The level texts are stand-ins: the map is game-neutral.
    /// </summary>
    public sealed class PackMapTests
    {
        private static readonly PackId Lot = Id("lot");

        [Fact]
        public void The_map_names_what_the_update_does_at_each_slot()
        {
            PackMap map = PackMap.Between(Pack(1, 0, 1, 2, 4), Pack(2, 0, 2, 3, 4, 5));

            Assert.Equal((GameKind.Jam, Lot, PackVersion.First, new PackVersion(2)), (map.Game, map.Pack, map.OldVersion, map.NewVersion));
            Assert.Equal(new[] { Kept(0), Dropped(1), Kept(2), Added(3), Kept(4), Added(5) }, map.Slots);
        }

        [Fact]
        public void The_map_refuses_two_games_two_pack_ids_and_a_version_that_is_not_the_released_one_plus_one()
        {
            PackFile released = Pack(2, 0);

            Assert.Equal("next", Assert.Throws<ArgumentException>(() => PackMap.Between(released, PackOf(GameKind.Sort, Lot, 3, 0))).ParamName);
            Assert.Equal("next", Assert.Throws<ArgumentException>(() => PackMap.Between(released, PackOf(GameKind.Jam, Id("lot-2"), 3, 0))).ParamName);
            Assert.Equal("newVersion", Assert.Throws<ArgumentException>(() => PackMap.Between(released, Pack(2, 0))).ParamName);
            Assert.Equal("newVersion", Assert.Throws<ArgumentException>(() => PackMap.Between(released, Pack(4, 0))).ParamName);
            Assert.Equal("newVersion", Assert.Throws<ArgumentException>(() => PackMap.Between(released, Pack(1, 0))).ParamName);
        }

        [Fact]
        public void A_won_level_stays_won_with_its_stars_and_the_place_keeps_its_slot()
        {
            // Levels 1-3 won, level 4 next. Every level keeps its id; the ones ahead, the place's included, play the new boards.
            PackMap map = Map(new[] { 0, 1, 2, 3, 4 }, new[] { 0, 1, 2, 3, 4 });

            PackProgress progress = Applied(map, Progress(At(3), Won(0, LevelStars.Three), Won(1, LevelStars.One), Won(2, LevelStars.Two)));

            Assert.Equal((Lot, new PackVersion(2)), (progress.Pack, progress.Version));
            Assert.Equal(new[] { Won(0, LevelStars.Three), Won(1, LevelStars.One), Won(2, LevelStars.Two) }, progress.Won);
            Assert.Equal(At(3), progress.Place);
            Assert.Empty(progress.LeftTheMap);
        }

        [Fact]
        public void A_replay_plays_the_new_board_and_its_stars_change_only_if_the_replay_beats_them()
        {
            PackMap map = Map(new[] { 0, 1 }, new[] { 0, 1 });
            WonLevel won = Assert.Single(Applied(map, Progress(At(1), Won(0, LevelStars.Two))).Won);

            Assert.Equal(Level(0), won.Level);
            Assert.Same(won, won.AfterReplay(LevelStars.One));
            Assert.Same(won, won.AfterReplay(LevelStars.Two));
            Assert.Equal(Won(0, LevelStars.Three), won.AfterReplay(LevelStars.Three));
        }

        [Fact]
        public void A_won_level_whose_slot_loses_its_level_leaves_the_map_and_stays_in_the_stats()
        {
            // Slot 1 has no level in the new version. Levels 1-3 were won and level 4 was next; the visible numbers close up,
            // so the player sees levels 1 and 2 won and level 3 next, with no gap.
            PackFile next = Pack(2, 0, 2, 3, 4);
            PackMap map = PackMap.Between(Pack(1, 0, 1, 2, 3, 4), next);

            PackProgress progress = Applied(map, Progress(At(3), Won(0, LevelStars.One), Won(1, LevelStars.Three), Won(2, LevelStars.Two)));

            Assert.Equal(new[] { Won(0, LevelStars.One), Won(2, LevelStars.Two) }, progress.Won);
            Assert.Equal(new[] { Won(1, LevelStars.Three) }, progress.LeftTheMap);
            Assert.Equal(At(3), progress.Place);
            Assert.Equal(new[] { 1, 2 }, progress.Won.Select(won => VisibleNumber(next, won.Level)));
            Assert.Equal(3, VisibleNumber(next, Level(3)));
        }

        [Fact]
        public void A_new_level_behind_the_place_opens_unwon_and_blocks_nothing()
        {
            // Slot 2 had no level (the generator rejected it) and now has one, behind the player's place at slot 4.
            PackMap map = Map(new[] { 0, 1, 3, 4 }, new[] { 0, 1, 2, 3, 4 });

            PackProgress progress = Applied(map, Progress(At(4), Won(0, LevelStars.One), Won(1, LevelStars.One), Won(3, LevelStars.One)));

            Assert.Equal(At(4), progress.Place);
            Assert.DoesNotContain(progress.Won, won => won.Level == Level(2));
        }

        [Fact]
        public void A_place_whose_slot_loses_its_level_moves_on_to_the_next_level_the_new_version_has()
        {
            PackProgress atThree = Progress(At(3), Won(0, LevelStars.One), Won(1, LevelStars.One), Won(2, LevelStars.One));

            Assert.Equal(At(4), Applied(Map(new[] { 0, 1, 2, 3, 4 }, new[] { 0, 1, 2, 4 }), atThree).Place);
            Assert.Equal(new PackPlace.Finished(), Applied(Map(new[] { 0, 1, 2, 3 }, new[] { 0, 1, 2 }), atThree).Place);
        }

        [Fact]
        public void A_finished_player_moves_on_only_to_levels_added_past_the_released_version_s_last()
        {
            PackProgress finished = Progress(new PackPlace.Finished(), Won(0, LevelStars.Two), Won(2, LevelStars.Two));

            Assert.Equal(At(3), Applied(Map(new[] { 0, 2 }, new[] { 0, 1, 2, 3, 4 }), finished).Place);
            Assert.Equal(new PackPlace.Finished(), Applied(Map(new[] { 0, 2 }, new[] { 0, 1, 2 }), finished).Place);

            // Slot 2 is open but unwon, as an earlier update added it behind the place: the place still moves on only past it.
            PackProgress finishedWithTheLastLevelUnwon = Progress(new PackPlace.Finished(), Won(0, LevelStars.Two));
            Assert.Equal(At(3), Applied(Map(new[] { 0, 2 }, new[] { 0, 1, 2, 3 }), finishedWithTheLastLevelUnwon).Place);

            // A released version with no level: the place moves to the first level added.
            Assert.Equal(At(0), Applied(Map(Array.Empty<int>(), new[] { 0, 1 }), Progress(new PackPlace.Finished())).Place);
        }

        [Fact]
        public void A_finished_player_whose_last_level_is_dropped_keeps_its_win_off_the_map()
        {
            // The released version's last level, at slot 2, is dropped: its win leaves the map, and the place moves on only
            // to a level added past slot 2, not to the one added at slot 1.
            PackProgress finished = Progress(new PackPlace.Finished(), Won(0, LevelStars.One), Won(2, LevelStars.Three));

            PackProgress withNothingAdded = Applied(Map(new[] { 0, 2 }, new[] { 0, 1 }), finished);
            PackProgress withALevelAdded = Applied(Map(new[] { 0, 2 }, new[] { 0, 1, 3 }), finished);

            Assert.Equal(new PackPlace.Finished(), withNothingAdded.Place);
            Assert.Equal(At(3), withALevelAdded.Place);
            Assert.All(new[] { withNothingAdded, withALevelAdded }, progress =>
            {
                Assert.Equal(new[] { Won(0, LevelStars.One) }, progress.Won);
                Assert.Equal(new[] { Won(2, LevelStars.Three) }, progress.LeftTheMap);
            });
        }

        [Fact]
        public void A_finished_player_whose_last_level_was_dropped_carries_on_through_the_next_versions()
        {
            // Version 2 drops slot 2, the last level the player won, so its win is off the map past version 2's last level.
            // Version 3 changes no slot; version 4 gives slot 2 a level again and adds one at slot 3. The win comes back,
            // and the place moves on only to slot 3.
            PackMap toSecond = PackMap.Between(Pack(1, 0, 2), Pack(2, 0, 1));
            PackMap toThird = PackMap.Between(Pack(2, 0, 1), Pack(3, 0, 1));
            PackMap toFourth = PackMap.Between(Pack(3, 0, 1), Pack(4, 0, 1, 2, 3));
            PackProgress onSecond = Applied(toSecond, Progress(new PackPlace.Finished(), Won(0, LevelStars.One), Won(2, LevelStars.Three)));

            PackProgress onThird = Applied(toThird, onSecond);
            PackProgress onFourth = Applied(toFourth, onThird);

            Assert.Equal(new PackPlace.Finished(), onThird.Place);
            Assert.Equal(new[] { Won(2, LevelStars.Three) }, onThird.LeftTheMap);
            Assert.Equal(new[] { Won(0, LevelStars.One), Won(2, LevelStars.Three) }, onFourth.Won);
            Assert.Empty(onFourth.LeftTheMap);
            Assert.Equal(At(3), onFourth.Place);
        }

        [Fact]
        public void A_player_finished_by_a_dropped_place_plays_it_when_a_later_version_has_it_again()
        {
            // Slot 3 was next when version 2 dropped it, the pack's last level, so the player finished without winning it.
            PackMap toSecond = PackMap.Between(Pack(1, 0, 1, 2, 3), Pack(2, 0, 1, 2));
            PackMap toThird = PackMap.Between(Pack(2, 0, 1, 2), Pack(3, 0, 1, 2, 3));
            PackProgress onSecond = Applied(toSecond, Progress(At(3), Won(0, LevelStars.One), Won(1, LevelStars.One), Won(2, LevelStars.One)));

            Assert.Equal(new PackPlace.Finished(), onSecond.Place);
            Assert.Equal(At(3), Applied(toThird, onSecond).Place);
        }

        [Fact]
        public void Wins_come_out_in_slot_order_however_the_save_lists_them()
        {
            // The save lists its wins backwards, and holds a win off the map from an earlier update, at slot 5. This update
            // drops slot 2, so both lists come out in slot order, the new drop before the earlier one.
            PackMap map = Map(new[] { 0, 1, 2, 3, 4, 6, 7 }, new[] { 0, 1, 3, 4, 6, 7 });
            PackProgress progress = Progress(
                At(7),
                won: new[] { Won(6, LevelStars.One), Won(4, LevelStars.Two), Won(3, LevelStars.Three), Won(2, LevelStars.One), Won(1, LevelStars.Two), Won(0, LevelStars.Three) },
                leftTheMap: new[] { Won(5, LevelStars.Two) });

            PackProgress carried = Applied(map, progress);

            Assert.Equal(new[] { Won(0, LevelStars.Three), Won(1, LevelStars.Two), Won(3, LevelStars.Three), Won(4, LevelStars.Two), Won(6, LevelStars.One) }, carried.Won);
            Assert.Equal(new[] { Won(2, LevelStars.One), Won(5, LevelStars.Two) }, carried.LeftTheMap);
        }

        [Fact]
        public void Maps_carry_progress_on_one_after_another_and_each_applies_only_to_its_released_version()
        {
            PackMap toSecond = PackMap.Between(Pack(1, 0, 1, 2, 3), Pack(2, 0, 2, 3));
            PackMap toThird = PackMap.Between(Pack(2, 0, 2, 3), Pack(3, 0, 2, 3, 4));
            PackProgress onFirst = Progress(At(3), Won(0, LevelStars.One), Won(1, LevelStars.Two), Won(2, LevelStars.Three));

            PackProgress onSecond = Applied(toSecond, onFirst);
            PackProgress onThird = Applied(toThird, onSecond);

            Assert.IsType<PackMapResult.LaterVersion>(toSecond.ApplyTo(onSecond));
            Assert.IsType<PackMapResult.LaterVersion>(toSecond.ApplyTo(onThird));
            Assert.IsType<PackMapResult.EarlierVersion>(toThird.ApplyTo(onFirst));
            Assert.Equal((Lot, new PackVersion(3)), (onThird.Pack, onThird.Version));
            Assert.Equal(new[] { Won(0, LevelStars.One), Won(2, LevelStars.Three) }, onThird.Won);
            Assert.Equal(new[] { Won(1, LevelStars.Two) }, onThird.LeftTheMap);
            Assert.Equal(At(3), onThird.Place);
        }

        [Fact]
        public void A_slot_that_has_a_level_again_brings_its_win_back_with_its_stars()
        {
            // Version 2 drops slot 1, so its win leaves the map; version 3 gives slot 1 a level again.
            PackMap toSecond = PackMap.Between(Pack(1, 0, 1, 2), Pack(2, 0, 2));
            PackMap toThird = PackMap.Between(Pack(2, 0, 2), Pack(3, 0, 1, 2));

            PackProgress onSecond = Applied(toSecond, Progress(At(2), Won(0, LevelStars.Two), Won(1, LevelStars.Three)));
            PackProgress onThird = Applied(toThird, onSecond);

            Assert.Equal(new[] { Won(1, LevelStars.Three) }, onSecond.LeftTheMap);
            Assert.Equal(new[] { Won(0, LevelStars.Two), Won(1, LevelStars.Three) }, onThird.Won);
            Assert.Empty(onThird.LeftTheMap);
            Assert.Equal(At(2), onThird.Place);
        }

        [Fact]
        public void A_map_does_not_apply_to_progress_in_another_pack()
        {
            PackId other = Id("other");
            var progress = new PackProgress(other, PackVersion.First, won: default, new PackPlace.At(LevelOf(other, 0)), leftTheMap: default);

            Assert.IsType<PackMapResult.OtherPack>(Map(new[] { 0 }, new[] { 0 }).ApplyTo(progress));
        }

        [Fact]
        public void Progress_at_a_slot_where_the_released_version_has_no_level_is_refused()
        {
            // The released version has no level at slot 2 (the generator rejected it) or past slot 3.
            PackMap map = Map(new[] { 0, 1, 3 }, new[] { 0, 1, 2, 3 });

            Assert.Equal(Refused(2, PackMapRefusal.NotInTheReleasedVersion), map.ApplyTo(Progress(At(3), Won(0, LevelStars.One), Won(2, LevelStars.One))));
            Assert.Equal(Refused(2, PackMapRefusal.NotInTheReleasedVersion), map.ApplyTo(Progress(At(2), Won(0, LevelStars.One))));
            Assert.Equal(Refused(5, PackMapRefusal.NotInTheReleasedVersion), map.ApplyTo(Progress(At(5), Won(0, LevelStars.One))));
        }

        [Fact]
        public void A_win_at_or_past_the_place_is_refused_as_only_a_win_reaches_it()
        {
            PackMap map = Map(new[] { 0, 1, 2, 3 }, new[] { 0, 1, 2, 3 });

            // A win at the place itself never reaches the map: PackProgress refuses it.
            Assert.Equal(Refused(3, PackMapRefusal.WonAtOrPastThePlace), map.ApplyTo(Progress(At(1), Won(0, LevelStars.One), Won(3, LevelStars.One))));
            Assert.Equal(Refused(5, PackMapRefusal.WonAtOrPastThePlace), map.ApplyTo(Progress(At(1), won: Array.Empty<WonLevel>(), leftTheMap: new[] { Won(5, LevelStars.One) })));
        }

        [Fact]
        public void A_level_off_the_map_where_the_released_version_has_a_level_is_refused()
        {
            PackMap map = Map(new[] { 0, 1, 2 }, new[] { 0, 1, 2 });

            Assert.Equal(
                Refused(1, PackMapRefusal.LeftTheMapButInTheReleasedVersion),
                map.ApplyTo(Progress(At(2), won: new[] { Won(0, LevelStars.One) }, leftTheMap: new[] { Won(1, LevelStars.One) })));
        }

        [Fact]
        public void Progress_refuses_what_a_save_of_the_pack_cannot_hold()
        {
            WonLevel first = Won(0, LevelStars.One);
            LevelId anotherPacks = LevelOf(Id("lot-2"), 0);

            AssertRefused("pack", () => new PackProgress(default, PackVersion.First, won: default, At(0), leftTheMap: default));
            AssertRefused("version", () => new PackProgress(Lot, default, won: default, At(0), leftTheMap: default));
            Assert.Equal("place", Assert.Throws<ArgumentNullException>(() => new PackProgress(Lot, PackVersion.First, won: default, null!, leftTheMap: default)).ParamName);
            AssertRefused("place", () => Progress(new PackPlace.At(anotherPacks)));
            AssertRefused("place", () => Progress(At(0), first));
            AssertRefused("place", () => Progress(At(0), won: Array.Empty<WonLevel>(), leftTheMap: new[] { first }));
            AssertRefused("won", () => Progress(At(2), new WonLevel(anotherPacks, LevelStars.One)));
            AssertRefused("won", () => Progress(At(2), new WonLevel(LevelId.Parse("lot-00001").Or(default), LevelStars.One)));
            AssertRefused("won", () => Progress(At(2), first, first));
            AssertRefused("leftTheMap", () => Progress(At(2), won: Array.Empty<WonLevel>(), leftTheMap: new[] { new WonLevel(anotherPacks, LevelStars.One) }));
            AssertRefused("leftTheMap", () => Progress(At(2), won: new[] { first }, leftTheMap: new[] { first }));
        }

        [Fact]
        public void A_won_level_has_an_id_and_one_to_three_stars()
        {
            AssertRefused("level", () => new WonLevel(default, LevelStars.One));
            AssertRefused("stars", () => new WonLevel(Level(0), (LevelStars)0));
            AssertRefused("stars", () => new WonLevel(Level(0), (LevelStars)4));
            AssertRefused("stars", () => Won(0, LevelStars.Three).AfterReplay((LevelStars)0));
            Assert.Equal(new[] { 1, 2, 3 }, Enum.GetValues<LevelStars>().Select(stars => (int)stars));
        }

        private static PackMap Map(int[] releasedSlots, int[] nextSlots) => PackMap.Between(Pack(1, releasedSlots), Pack(2, nextSlots));

        private static PackProgress Applied(PackMap map, PackProgress progress) =>
            Assert.IsType<PackMapResult.Applied>(map.ApplyTo(progress)).Progress;

        /// <summary>Progress on version 1 with nothing off the map.</summary>
        private static PackProgress Progress(PackPlace place, params WonLevel[] won) =>
            Progress(place, won, leftTheMap: Array.Empty<WonLevel>());

        private static PackProgress Progress(PackPlace place, WonLevel[] won, WonLevel[] leftTheMap) =>
            new(Lot, PackVersion.First, won: ReadOnlyArray.Of(won), place, leftTheMap: ReadOnlyArray.Of(leftTheMap));

        private static PackFile Pack(int version, params int[] slots) => PackOf(GameKind.Jam, Lot, version, slots);

        private static PackFile PackOf(GameKind game, PackId pack, int version, params int[] slots) => new(
            game,
            pack,
            new PackVersion(version),
            rulesVersion: 1,
            new GeneratorVersion(1),
            levels: ReadOnlyArray.CopyOf(slots.Select(slot => StandIn(pack, version, slot))),
            retired: default);

        /// <summary>A stand-in level whose board is the version's own, as a rebuild's can be.</summary>
        private static PackLevel StandIn(PackId pack, int version, int slot)
        {
            string text = "board " + slot.ToString(CultureInfo.InvariantCulture) + " of version " + version.ToString(CultureInfo.InvariantCulture);
            return new PackLevel(LevelOf(pack, slot), new LevelIndex(slot), LevelFingerprint.OfText(text), text);
        }

        /// <summary>The number the player sees: the level's place in the pack's levels, from 1.</summary>
        private static int VisibleNumber(PackFile pack, LevelId level) =>
            pack.Levels.Select((entry, index) => (entry.Level, Number: index + 1)).Single(entry => entry.Level == level).Number;

        private static PackMapSlot Kept(int slot) => new(new LevelIndex(slot), SlotChange.Kept);

        private static PackMapSlot Dropped(int slot) => new(new LevelIndex(slot), SlotChange.Dropped);

        private static PackMapSlot Added(int slot) => new(new LevelIndex(slot), SlotChange.Added);

        private static PackMapResult.Refused Refused(int slot, PackMapRefusal reason) => new(Level(slot), reason);

        private static WonLevel Won(int slot, LevelStars stars) => new(Level(slot), stars);

        private static PackPlace.At At(int slot) => new(Level(slot));

        private static LevelId Level(int slot) => LevelOf(Lot, slot);

        private static LevelId LevelOf(PackId pack, int slot) => LevelId.For(pack, new LevelIndex(slot)).Or(default);

        private static PackId Id(string text) => PackId.Parse(text).Or(default);

        private static void AssertRefused(string parameter, Action build)
        {
            ArgumentException refusal = Assert.ThrowsAny<ArgumentException>(build);

            Assert.Equal(parameter, refusal.ParamName);
        }

        private static void AssertRefused<T>(string parameter, Func<T> build) => AssertRefused(parameter, () => { build(); });
    }
}
