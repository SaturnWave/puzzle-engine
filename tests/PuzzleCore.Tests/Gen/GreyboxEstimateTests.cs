using System;
using PuzzleCore.Gen;
using PuzzleCore.Jam;
using PuzzleCore.Randomness;
using PuzzleCore.Tests.Support;
using Xunit;

namespace PuzzleCore.Tests.Gen
{
    /// <summary>
    /// The greybox pack's estimated build time (P9): each kind's slot times per level of that kind built, rejected slots
    /// included, for 40 covered and 40 plain levels; a kind's slots are those its content plan covers or leaves plain.
    /// </summary>
    public sealed class GreyboxEstimateTests
    {
        private static readonly PackId Campaign = PackId.Parse("campaign-jam").Or(default);

        [Fact]
        public void The_estimate_takes_each_kinds_time_per_level_it_built_for_forty_levels_of_each()
        {
            // Slots 24 and 29 are covered in the golden plan, and the others plain. A rejected slot's time counts against its kind.
            BuildResult built = LotGateRun.Build(Campaign, Plans.Golden, 1)[0].Result;
            TimedSlot[] slots =
            {
                new(new PackSlot(new LevelIndex(0), built), 300),
                new(new PackSlot(new LevelIndex(1), new BuildResult.Rejected(BuildFailure.PlainRejected)), 500),
                new(new PackSlot(new LevelIndex(2), built), 400),
                new(new PackSlot(new LevelIndex(24), built), 1_000),
                new(new PackSlot(new LevelIndex(29), new BuildResult.Rejected(BuildFailure.CoverRejected)), 2_000),
            };

            Assert.True(GreyboxEstimate.Of(slots, Plans.Golden).TryGet(out GreyboxEstimate? estimate));
            Assert.Equal(new GreyboxEstimate(CoveredTicksPerLevel: 3_000, PlainTicksPerLevel: 600), estimate);
            Assert.Equal((40 * 3_000L) + (40 * 600L), estimate.Ticks);
        }

        [Fact]
        public void There_is_no_estimate_without_a_built_level_of_each_kind()
        {
            BuildResult built = LotGateRun.Build(Campaign, Plans.Golden, 1)[0].Result;
            var coverRejected = new BuildResult.Rejected(BuildFailure.CoverRejected);
            var plainRejected = new BuildResult.Rejected(BuildFailure.PlainRejected);

            Assert.False(GreyboxEstimate.Of(new TimedSlot[] { new(new PackSlot(new LevelIndex(0), built), 1), new(new PackSlot(new LevelIndex(24), coverRejected), 1) }, Plans.Golden).HasValue);
            Assert.False(GreyboxEstimate.Of(new TimedSlot[] { new(new PackSlot(new LevelIndex(1), plainRejected), 1), new(new PackSlot(new LevelIndex(24), built), 1) }, Plans.Golden).HasValue);
            Assert.False(GreyboxEstimate.Of(Array.Empty<TimedSlot>(), Plans.Golden).HasValue);
        }
    }
}
