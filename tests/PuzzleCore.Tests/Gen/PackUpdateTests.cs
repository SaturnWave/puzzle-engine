using System;
using System.IO;
using System.Linq;
using PuzzleCore.Gen;
using PuzzleCore.Packs;
using PuzzleCore.Randomness;
using PuzzleCore.Records;
using PuzzleCore.Tests.Support;
using Xunit;

namespace PuzzleCore.Tests.Gen
{
    /// <summary>
    /// The pack writer's next version of a released pack (Q120, Q155): the rebuilt pack one version up under the same id,
    /// with each board it replaces or drops retired, and the map from the released version, written beside it. The
    /// released pack is the golden plan's slots 0-2 and the rebuilt one its slots 0-3, so the update only adds a level.
    /// </summary>
    public sealed class PackUpdateTests : IDisposable
    {
        private static readonly PackId Sample = PackId.Parse("update-sample").Or(default);

        private static readonly Lazy<(GradedLotPack Built, GradedLotPack Rebuilt)> Packs = new(() => (
            LotPackWriter.Build(Sample, Plans.Golden, 3),
            LotPackWriter.Build(Sample, Plans.Golden, 4)));

        private readonly string _folder = Path.Combine(Path.GetTempPath(), "puzzle-pack-update-" + Guid.NewGuid().ToString("N"));

        private static PackFile Released => LotPackWriter.ContainerOf(Packs.Value.Built);

        private static GradedLotPack Rebuilt => Packs.Value.Rebuilt;

        public void Dispose()
        {
            if (Directory.Exists(_folder))
            {
                Directory.Delete(_folder, recursive: true);
            }
        }

        [Fact]
        public void An_update_that_only_adds_a_level_keeps_every_released_board()
        {
            PackFile released = Released;

            PackUpdate update = LotPackWriter.NextVersionOf(released, Rebuilt);

            Assert.Equal((Sample, new PackVersion(2)), (update.Pack.Pack, update.Pack.PackVersion));
            Assert.Equal(LotPackWriter.ContainerOf(Rebuilt).Levels, update.Pack.Levels);
            Assert.Equal(released.Levels, update.Pack.Levels.Take(3));
            Assert.Empty(update.Pack.Retired);
            Assert.Equal((Sample, PackVersion.First, new PackVersion(2)), (update.Map.Pack, update.Map.OldVersion, update.Map.NewVersion));
            Assert.Equal(new[] { Slot(0, SlotChange.Kept), Slot(1, SlotChange.Kept), Slot(2, SlotChange.Kept), Slot(3, SlotChange.Added) }, update.Map.Slots);
        }

        [Fact]
        public void The_next_version_counts_on_from_the_released_one()
        {
            PackUpdate update = LotPackWriter.NextVersionOf(ReleasedAs(2, Released.Levels, retired: default), Rebuilt);

            Assert.Equal((new PackVersion(3), new PackVersion(2), new PackVersion(3)), (update.Pack.PackVersion, update.Map.OldVersion, update.Map.NewVersion));
        }

        [Fact]
        public void The_next_version_retires_each_board_it_replaces_or_drops_in_slot_order_after_those_retired_before()
        {
            // A released version 3 whose slot 1 holds a board that replaced an older one, whose slot 2 held another board
            // before, and which has a level at slot 9 that the rebuild has not.
            PackLevel olderAtOne = StandIn(1, "an older board");
            PackLevel olderAtTwo = StandIn(2, "an older board at slot 2");
            PackLevel replaced = StandIn(1, "the board the update replaces");
            PackLevel dropped = StandIn(9, "a board the update drops");
            PackFile released = ReleasedAs(
                3,
                levels: ReadOnlyArray.Of(Released.Levels[0], replaced, Released.Levels[2], dropped),
                retired: ReadOnlyArray.Of(olderAtOne, olderAtTwo));

            PackUpdate update = LotPackWriter.NextVersionOf(released, Rebuilt);

            Assert.Equal(new[] { olderAtOne, replaced, olderAtTwo, dropped }, update.Pack.Retired);
            Assert.Equal(
                new[] { Slot(0, SlotChange.Kept), Slot(1, SlotChange.Kept), Slot(2, SlotChange.Kept), Slot(3, SlotChange.Added), Slot(9, SlotChange.Dropped) },
                update.Map.Slots);
        }

        [Fact]
        public void A_board_that_the_next_version_has_again_leaves_the_retired_list()
        {
            // Version 2 holds another board at slot 1 and retired version 1's, which the rebuild makes again.
            PackLevel another = StandIn(1, "another board");
            PackFile released = ReleasedAs(
                2,
                levels: ReadOnlyArray.Of(Released.Levels[0], another, Released.Levels[2]),
                retired: ReadOnlyArray.Of(Released.Levels[1]));

            PackUpdate update = LotPackWriter.NextVersionOf(released, Rebuilt);

            Assert.Equal(Released.Levels[1], update.Pack.Levels[1]);
            Assert.Equal(new[] { another }, update.Pack.Retired);
        }

        [Fact]
        public void The_writer_refuses_another_id_another_game_other_rules_and_an_update_that_changes_no_level()
        {
            PackFile released = Released;
            PackFile sort = new(GameKind.Sort, released.Pack, released.PackVersion, released.RulesVersion, released.GeneratorVersion, released.Levels, released.Retired);
            PackFile otherRules = new(GameKind.Jam, released.Pack, released.PackVersion, released.RulesVersion + 1, released.GeneratorVersion, released.Levels, released.Retired);
            GradedLotPack anotherId = LotPackWriter.Build(PackId.Parse("update-sample-2").Or(default), Plans.Golden, 0);
            GradedLotPack unchanged = Packs.Value.Built;

            Assert.Equal("rebuilt", Assert.Throws<ArgumentException>(() => LotPackWriter.NextVersionOf(released, anotherId)).ParamName);
            Assert.Equal("released", Assert.Throws<ArgumentException>(() => LotPackWriter.NextVersionOf(sort, Rebuilt)).ParamName);
            Assert.Equal("released", Assert.Throws<ArgumentException>(() => LotPackWriter.NextVersionOf(otherRules, Rebuilt)).ParamName);
            Assert.Equal("rebuilt", Assert.Throws<ArgumentException>(() => LotPackWriter.NextVersionOf(released, unchanged)).ParamName);
            Assert.Throws<ArgumentException>(() => LotPackFiles.Write(unchanged, _folder, released));
            Assert.False(Directory.Exists(_folder));
        }

        [Fact]
        public void Writing_the_next_version_puts_the_map_beside_the_pack()
        {
            LotPackFiles.Write(Rebuilt, _folder, Released);

            string[] expected = Rebuilt.Levels.Select(lot => LotPackFiles.LevelFileName(lot.Id))
                .Concat(new[]
                {
                    LotPackFiles.PackFileName(Sample), LotPackFiles.PresentationFileName(Sample), LotPackFiles.GradesFileName(Sample),
                    LotPackFiles.BuildReportFileName(Sample), "update-sample.v2.pack-map.json",
                })
                .OrderBy(name => name, StringComparer.Ordinal)
                .ToArray();
            Assert.Equal(expected, Directory.GetFiles(_folder).Select(path => Path.GetFileName(path)).OrderBy(name => name, StringComparer.Ordinal));
            PackUpdate update = LotPackWriter.NextVersionOf(Released, Rebuilt);
            Assert.Equal(update.Pack, Assert.IsType<PackReadResult.Read>(PackJson.Read(TextOf(LotPackFiles.PackFileName(Sample)))).File);
            Assert.Equal(update.Map, Assert.IsType<PackMapReadResult.Read>(PackMapJson.Read(TextOf(LotPackFiles.MapFileName(Sample, new PackVersion(2))))).Map);
        }

        private string TextOf(string fileName) => File.ReadAllText(Path.Combine(_folder, fileName));

        /// <summary>The released pack's header with another version, levels and retired boards.</summary>
        private static PackFile ReleasedAs(int version, ReadOnlyArray<PackLevel> levels, ReadOnlyArray<PackLevel> retired) =>
            new(GameKind.Jam, Sample, new PackVersion(version), Released.RulesVersion, Released.GeneratorVersion, levels, retired);

        /// <summary>A stand-in board at one of the pack's slots: the pack keeps texts as they are.</summary>
        private static PackLevel StandIn(int slot, string text) =>
            new(LevelId.For(Sample, new LevelIndex(slot)).Or(default), new LevelIndex(slot), LevelFingerprint.OfText(text), text);

        private static PackMapSlot Slot(int slot, SlotChange change) => new(new LevelIndex(slot), change);
    }
}
