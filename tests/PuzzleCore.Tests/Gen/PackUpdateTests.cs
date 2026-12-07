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
    /// The pack writer's next version of a released pack (Q120): the rebuilt pack one version up under its new id, and the
    /// map from the released version, written beside it. The released pack is the golden plan's slots 0-2, the rebuilt one
    /// its slots 0-3 under another id.
    /// </summary>
    public sealed class PackUpdateTests : IDisposable
    {
        private static readonly PackId ReleasedId = PackId.Parse("update-sample").Or(default);
        private static readonly PackId RebuiltId = PackId.Parse("update-sample-2").Or(default);

        private static readonly Lazy<(PackFile Released, GradedLotPack Rebuilt)> Packs = new(() => (
            LotPackWriter.ContainerOf(LotPackWriter.Build(ReleasedId, Plans.Golden, 3)),
            LotPackWriter.Build(RebuiltId, Plans.Golden, 4)));

        private readonly string _folder = Path.Combine(Path.GetTempPath(), "puzzle-pack-update-" + Guid.NewGuid().ToString("N"));

        public void Dispose()
        {
            if (Directory.Exists(_folder))
            {
                Directory.Delete(_folder, recursive: true);
            }
        }

        [Fact]
        public void The_next_version_is_the_rebuilt_pack_one_version_up_with_the_map_from_the_released_one()
        {
            (PackFile released, GradedLotPack rebuilt) = Packs.Value;

            PackUpdate update = LotPackWriter.NextVersionOf(released, rebuilt);

            Assert.Equal((RebuiltId, new PackVersion(2)), (update.Pack.Pack, update.Pack.PackVersion));
            Assert.Equal(LotPackWriter.ContainerOf(rebuilt).Levels, update.Pack.Levels);
            Assert.Empty(update.Pack.Retired);
            Assert.Equal(
                new PackMapSlot[] { Mapped(0), Mapped(1), Mapped(2), new PackMapSlot.Added(new LevelIndex(3), LevelOf(RebuiltId, 3)) },
                update.Map.Slots);
            Assert.Equal((ReleasedId, PackVersion.First, RebuiltId, new PackVersion(2)), (update.Map.OldPack, update.Map.OldVersion, update.Map.NewPack, update.Map.NewVersion));
        }

        [Fact]
        public void The_next_version_counts_on_from_the_released_one()
        {
            (PackFile released, GradedLotPack rebuilt) = Packs.Value;
            PackFile secondRelease = new(released.Game, released.Pack, new PackVersion(2), released.RulesVersion, released.GeneratorVersion, released.Levels, released.Retired);

            PackUpdate update = LotPackWriter.NextVersionOf(secondRelease, rebuilt);

            Assert.Equal((new PackVersion(3), new PackVersion(2), new PackVersion(3)), (update.Pack.PackVersion, update.Map.OldVersion, update.Map.NewVersion));
        }

        [Fact]
        public void The_writer_refuses_a_rebuilt_pack_under_the_released_id_and_a_released_pack_of_another_game()
        {
            (PackFile released, GradedLotPack rebuilt) = Packs.Value;
            PackFile sort = new(GameKind.Sort, released.Pack, released.PackVersion, released.RulesVersion, released.GeneratorVersion, released.Levels, released.Retired);
            GradedLotPack sameId = LotPackWriter.Build(ReleasedId, Plans.Golden, 0);

            Assert.Equal("rebuilt", Assert.Throws<ArgumentException>(() => LotPackWriter.NextVersionOf(released, sameId)).ParamName);
            Assert.Equal("released", Assert.Throws<ArgumentException>(() => LotPackWriter.NextVersionOf(sort, rebuilt)).ParamName);
            Assert.Throws<ArgumentException>(() => LotPackFiles.Write(sameId, _folder, released));
            Assert.False(Directory.Exists(_folder));
        }

        [Fact]
        public void Writing_the_next_version_puts_the_map_beside_the_pack()
        {
            (PackFile released, GradedLotPack rebuilt) = Packs.Value;

            LotPackFiles.Write(rebuilt, _folder, released);

            string[] expected = rebuilt.Levels.Select(lot => LotPackFiles.LevelFileName(lot.Id))
                .Concat(new[]
                {
                    LotPackFiles.PackFileName(RebuiltId), LotPackFiles.PresentationFileName(RebuiltId), LotPackFiles.GradesFileName(RebuiltId),
                    LotPackFiles.BuildReportFileName(RebuiltId), "update-sample-2.pack-map.json",
                })
                .OrderBy(name => name, StringComparer.Ordinal)
                .ToArray();
            Assert.Equal(expected, Directory.GetFiles(_folder).Select(path => Path.GetFileName(path)).OrderBy(name => name, StringComparer.Ordinal));
            PackUpdate update = LotPackWriter.NextVersionOf(released, rebuilt);
            Assert.Equal(update.Pack, Assert.IsType<PackReadResult.Read>(PackJson.Read(TextOf(LotPackFiles.PackFileName(RebuiltId)))).File);
            Assert.Equal(update.Map, Assert.IsType<PackMapReadResult.Read>(PackMapJson.Read(TextOf(LotPackFiles.MapFileName(RebuiltId)))).Map);
        }

        private string TextOf(string fileName) => File.ReadAllText(Path.Combine(_folder, fileName));

        private static PackMapSlot.Mapped Mapped(int slot) => new(new LevelIndex(slot), LevelOf(ReleasedId, slot), LevelOf(RebuiltId, slot));

        private static LevelId LevelOf(PackId pack, int slot) => LevelId.For(pack, new LevelIndex(slot)).Or(default);
    }
}
