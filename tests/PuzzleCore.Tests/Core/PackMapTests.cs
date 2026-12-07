using System;
using System.Linq;
using PuzzleCore.Packs;
using PuzzleCore.Randomness;
using PuzzleCore.Records;
using Xunit;

namespace PuzzleCore.Tests.Core
{
    /// <summary>
    /// A pack map built from two versions of a pack and applied to a player's progress (Q120), rule by rule. The released
    /// version is "lot" (version 1), the new one "lot-2" (version 2); each test lists the slots each version has a level at.
    /// The level texts are stand-ins: the map is game-neutral.
    /// </summary>
    public sealed class PackMapTests
    {
        private static readonly PackId Released = Id("lot");
        private static readonly PackId Next = Id("lot-2");

        [Fact]
        public void The_map_pairs_the_two_versions_slot_by_slot()
        {
            PackFile released = Pack(Released, 1, 0, 1, 2, 4);
            PackFile next = Pack(Next, 2, 0, 2, 3, 4, 5);

            PackMap map = PackMap.Between(released, next);

            Assert.Equal((GameKind.Jam, Released, PackVersion.First, Next, new PackVersion(2)), (map.Game, map.OldPack, map.OldVersion, map.NewPack, map.NewVersion));
            Assert.Equal(
                new PackMapSlot[]
                {
                    Mapped(0),
                    new PackMapSlot.Dropped(new LevelIndex(1), Old(1)),
                    Mapped(2),
                    new PackMapSlot.Added(new LevelIndex(3), New(3)),
                    Mapped(4),
                    new PackMapSlot.Added(new LevelIndex(5), New(5)),
                },
                map.Slots);
        }

        [Fact]
        public void The_map_refuses_two_games_one_pack_id_and_a_version_not_above_the_released_one()
        {
            PackFile released = Pack(Released, 2, 0);

            Assert.Equal("next", Assert.Throws<ArgumentException>(() => PackMap.Between(released, PackOf(GameKind.Sort, Next, 3, 0))).ParamName);
            Assert.Equal("newPack", Assert.Throws<ArgumentException>(() => PackMap.Between(released, Pack(Released, 3, 0))).ParamName);
            Assert.Equal("newVersion", Assert.Throws<ArgumentException>(() => PackMap.Between(released, Pack(Next, 2, 0))).ParamName);
        }

        [Fact]
        public void A_won_level_stays_won_with_its_stars_and_the_place_keeps_its_slot_on_the_new_board()
        {
            // Levels 1-3 won, level 4 next. Every level ahead, the place's included, plays the new version's board.
            PackMap map = Map(new[] { 0, 1, 2, 3, 4 }, new[] { 0, 1, 2, 3, 4 });

            PackProgress progress = Applied(map, Progress(At(Old(3)), Won(Old(0), LevelStars.Three), Won(Old(1), LevelStars.One), Won(Old(2), LevelStars.Two)));

            Assert.Equal(Next, progress.Pack);
            Assert.Equal(new[] { Won(New(0), LevelStars.Three), Won(New(1), LevelStars.One), Won(New(2), LevelStars.Two) }, progress.Won);
            Assert.Equal(At(New(3)), progress.Place);
            Assert.Empty(progress.LeftTheMap);
        }

        [Fact]
        public void A_replay_plays_the_new_board_and_its_stars_change_only_if_the_replay_beats_them()
        {
            PackMap map = Map(new[] { 0, 1 }, new[] { 0, 1 });
            WonLevel won = Assert.Single(Applied(map, Progress(At(Old(1)), Won(Old(0), LevelStars.Two))).Won);

            Assert.Equal(New(0), won.Level);
            Assert.Same(won, won.AfterReplay(LevelStars.One));
            Assert.Same(won, won.AfterReplay(LevelStars.Two));
            Assert.Equal(Won(New(0), LevelStars.Three), won.AfterReplay(LevelStars.Three));
        }

        [Fact]
        public void A_won_level_whose_slot_has_no_new_level_leaves_the_map_and_stays_in_the_stats()
        {
            // Slot 1 has no level in the new version. Levels 1-3 were won and level 4 was next; the visible numbers close up,
            // so the player sees levels 1 and 2 won and level 3 next, with no gap.
            PackFile next = Pack(Next, 2, 0, 2, 3, 4);
            PackMap map = PackMap.Between(Pack(Released, 1, 0, 1, 2, 3, 4), next);

            PackProgress progress = Applied(map, Progress(At(Old(3)), Won(Old(0), LevelStars.One), Won(Old(1), LevelStars.Three), Won(Old(2), LevelStars.Two)));

            Assert.Equal(new[] { Won(New(0), LevelStars.One), Won(New(2), LevelStars.Two) }, progress.Won);
            Assert.Equal(new[] { Won(Old(1), LevelStars.Three) }, progress.LeftTheMap);
            Assert.Equal(At(New(3)), progress.Place);
            Assert.Equal(new[] { 1, 2 }, progress.Won.Select(won => VisibleNumber(next, won.Level)));
            Assert.Equal(3, VisibleNumber(next, New(3)));
        }

        [Fact]
        public void A_new_level_behind_the_place_opens_unwon_and_blocks_nothing()
        {
            // Slot 2 had no level (the generator rejected it) and now has one, behind the player's place at slot 4.
            PackMap map = Map(new[] { 0, 1, 3, 4 }, new[] { 0, 1, 2, 3, 4 });

            PackProgress progress = Applied(map, Progress(At(Old(4)), Won(Old(0), LevelStars.One), Won(Old(1), LevelStars.One), Won(Old(3), LevelStars.One)));

            Assert.Equal(At(New(4)), progress.Place);
            Assert.DoesNotContain(progress.Won, won => won.Level == New(2));
        }

        [Fact]
        public void A_place_whose_slot_has_no_new_level_moves_on_to_the_next_level_the_new_version_has()
        {
            PackProgress atThree = Progress(At(Old(3)), Won(Old(0), LevelStars.One), Won(Old(1), LevelStars.One), Won(Old(2), LevelStars.One));

            Assert.Equal(At(New(4)), Applied(Map(new[] { 0, 1, 2, 3, 4 }, new[] { 0, 1, 2, 4 }), atThree).Place);
            Assert.Equal(new PackPlace.Finished(), Applied(Map(new[] { 0, 1, 2, 3 }, new[] { 0, 1, 2 }), atThree).Place);
        }

        [Fact]
        public void A_finished_player_moves_on_only_to_levels_added_past_the_released_version_s_last()
        {
            PackProgress finished = Progress(new PackPlace.Finished(), Won(Old(0), LevelStars.Two), Won(Old(2), LevelStars.Two));

            Assert.Equal(At(New(3)), Applied(Map(new[] { 0, 2 }, new[] { 0, 1, 2, 3, 4 }), finished).Place);
            Assert.Equal(new PackPlace.Finished(), Applied(Map(new[] { 0, 2 }, new[] { 0, 1, 2 }), finished).Place);
        }

        [Fact]
        public void Maps_carry_progress_on_one_after_another_and_each_applies_once()
        {
            PackId third = Id("lot-3");
            PackFile first = Pack(Released, 1, 0, 1, 2, 3);
            PackFile second = Pack(Next, 2, 0, 2, 3);
            PackMap toSecond = PackMap.Between(first, second);
            PackMap toThird = PackMap.Between(second, Pack(third, 3, 0, 2, 3));

            PackProgress onSecond = Applied(toSecond, Progress(At(Old(3)), Won(Old(0), LevelStars.One), Won(Old(1), LevelStars.Two), Won(Old(2), LevelStars.Three)));
            PackProgress onThird = Applied(toThird, onSecond);

            Assert.IsType<PackMapResult.OtherPack>(toSecond.ApplyTo(onSecond));
            Assert.Equal(third, onThird.Pack);
            Assert.Equal(new[] { Won(LevelOf(third, 0), LevelStars.One), Won(LevelOf(third, 2), LevelStars.Three) }, onThird.Won);
            Assert.Equal(new[] { Won(Old(1), LevelStars.Two) }, onThird.LeftTheMap);
            Assert.Equal(At(LevelOf(third, 3)), onThird.Place);
        }

        [Fact]
        public void A_map_does_not_apply_to_progress_in_another_pack()
        {
            PackId other = Id("other");
            var progress = new PackProgress(other, won: default, new PackPlace.At(LevelOf(other, 0)), leftTheMap: default);

            Assert.IsType<PackMapResult.OtherPack>(Map(new[] { 0 }, new[] { 0 }).ApplyTo(progress));
        }

        [Fact]
        public void Progress_that_names_a_level_the_released_version_lacks_is_refused()
        {
            // Slot 2 of the released version was rejected, so "lot-0002" is no level of it.
            PackMap map = Map(new[] { 0, 1, 3 }, new[] { 0, 1, 2, 3 });

            Assert.Equal(
                new PackMapResult.Refused(Old(2), PackMapRefusal.NotInTheReleasedPack),
                map.ApplyTo(Progress(At(Old(3)), Won(Old(0), LevelStars.One), Won(Old(2), LevelStars.One))));
            Assert.Equal(
                new PackMapResult.Refused(Old(2), PackMapRefusal.NotInTheReleasedPack),
                map.ApplyTo(Progress(At(Old(2)), Won(Old(0), LevelStars.One))));
        }

        [Fact]
        public void A_win_at_or_past_the_place_is_refused_as_only_a_win_reaches_it()
        {
            PackMap map = Map(new[] { 0, 1, 2, 3 }, new[] { 0, 1, 2, 3 });

            Assert.Equal(
                new PackMapResult.Refused(Old(3), PackMapRefusal.WonAtOrPastThePlace),
                map.ApplyTo(Progress(At(Old(1)), Won(Old(0), LevelStars.One), Won(Old(3), LevelStars.One))));
        }

        [Fact]
        public void Progress_refuses_what_a_save_of_the_pack_cannot_hold()
        {
            WonLevel first = Won(Old(0), LevelStars.One);

            AssertRefused("pack", () => new PackProgress(default, won: default, At(Old(0)), leftTheMap: default));
            Assert.Equal("place", Assert.Throws<ArgumentNullException>(() => new PackProgress(Released, won: default, null!, leftTheMap: default)).ParamName);
            AssertRefused("place", () => Progress(At(New(1))));
            AssertRefused("place", () => Progress(At(Old(0)), first));
            AssertRefused("won", () => Progress(At(Old(2)), Won(New(0), LevelStars.One)));
            AssertRefused("won", () => Progress(At(Old(2)), Won(LevelId.Parse("lot-00001").Or(default), LevelStars.One)));
            AssertRefused("won", () => Progress(At(Old(2)), first, first));
            AssertRefused("leftTheMap", () => new PackProgress(Released, won: ReadOnlyArray.Of(first), At(Old(2)), leftTheMap: ReadOnlyArray.Of(first)));
        }

        [Fact]
        public void A_won_level_has_an_id_and_one_to_three_stars()
        {
            AssertRefused("level", () => new WonLevel(default, LevelStars.One));
            AssertRefused("stars", () => new WonLevel(Old(0), (LevelStars)0));
            AssertRefused("stars", () => new WonLevel(Old(0), (LevelStars)4));
            AssertRefused("stars", () => Won(Old(0), LevelStars.Three).AfterReplay((LevelStars)0));
            Assert.Equal(new[] { 1, 2, 3 }, Enum.GetValues<LevelStars>().Select(stars => (int)stars));
        }

        private static PackMap Map(int[] releasedSlots, int[] nextSlots) =>
            PackMap.Between(Pack(Released, 1, releasedSlots), Pack(Next, 2, nextSlots));

        private static PackProgress Applied(PackMap map, PackProgress progress) =>
            Assert.IsType<PackMapResult.Applied>(map.ApplyTo(progress)).Progress;

        private static PackProgress Progress(PackPlace place, params WonLevel[] won) =>
            new(Released, won: ReadOnlyArray.Of(won), place, leftTheMap: default);

        private static PackFile Pack(PackId pack, int version, params int[] slots) => PackOf(GameKind.Jam, pack, version, slots);

        private static PackFile PackOf(GameKind game, PackId pack, int version, params int[] slots) => new(
            game,
            pack,
            new PackVersion(version),
            rulesVersion: 1,
            new GeneratorVersion(1),
            levels: ReadOnlyArray.CopyOf(slots.Select(slot => Level(pack, slot))),
            retired: default);

        private static PackLevel Level(PackId pack, int slot)
        {
            string text = "level " + slot.ToString(System.Globalization.CultureInfo.InvariantCulture);
            return new PackLevel(LevelOf(pack, slot), new LevelIndex(slot), LevelFingerprint.OfText(text), text);
        }

        /// <summary>The number the player sees: the level's place in the pack's levels, from 1.</summary>
        private static int VisibleNumber(PackFile pack, LevelId level) =>
            pack.Levels.Select((entry, index) => (entry.Level, Number: index + 1)).Single(entry => entry.Level == level).Number;

        private static PackMapSlot.Mapped Mapped(int slot) => new(new LevelIndex(slot), Old(slot), New(slot));

        private static WonLevel Won(LevelId level, LevelStars stars) => new(level, stars);

        private static PackPlace.At At(LevelId level) => new(level);

        private static LevelId Old(int slot) => LevelOf(Released, slot);

        private static LevelId New(int slot) => LevelOf(Next, slot);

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
