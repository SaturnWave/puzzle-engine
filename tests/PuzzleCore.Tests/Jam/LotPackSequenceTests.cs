using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PuzzleCore.Jam;
using PuzzleCore.Randomness;
using PuzzleCore.Tests.Support;
using Xunit;

namespace PuzzleCore.Tests.Jam
{
    /// <summary>
    /// A pack's slots built in order (P7): each against the window of the last 20 levels built before it, which a
    /// rejected slot leaves as it was; a slot alone differs only where the gate refused a try.
    /// </summary>
    public sealed class LotPackSequenceTests
    {
        private static readonly PackId CampaignJam = PackId.Parse("campaign-jam").Or(default);

        /// <summary>Its slot 39 is rejected by the plain generator.</summary>
        private static readonly PackId WithAReject = PackId.Parse("rung-sample-01").Or(default);

        [Fact]
        public void The_window_holds_the_last_twenty_levels_built_and_no_rejected_slot()
        {
            var sequence = new LotPackSequence(WithAReject, Plans.Golden);
            var built = new List<LotShape>();
            int rejected = 0;
            for (int index = 0; index < 45; index++)
            {
                PackSlot slot = sequence.BuildNext();

                Assert.Equal(new LevelIndex(index), slot.Slot);
                if (slot.Result is BuildResult.Built level)
                {
                    built.Add(LotShape.Of(level.Level.Level));
                }
                else
                {
                    rejected++;
                }

                int outside = Math.Max(0, built.Count - NoveltyWindow.Size);
                Assert.All(built.Skip(outside), shape => Assert.True(sequence.Recent.Holds(shape)));
                Assert.All(built.Take(outside), shape => Assert.False(sequence.Recent.Holds(shape)));
            }

            Assert.Equal(1, rejected);
        }

        [Fact]
        public void A_slot_with_a_recent_shape_is_built_differently()
        {
            // The window holds slot 0's own level before the sequence starts, as if a level before it had that shape.
            BuiltLevel alone = Assert.IsType<BuildResult.Built>(LotPackBuilder.Build(CampaignJam, new LevelIndex(0), Plans.Golden)).Level;
            var sequence = new LotPackSequence(CampaignJam, Plans.Golden, NoveltyWindow.Empty.With(LotShape.Of(alone.Level)));

            BuiltLevel gated = Assert.IsType<BuildResult.Built>(sequence.BuildNext().Result).Level;

            Assert.NotEqual(LotShape.Of(alone.Level), LotShape.Of(gated.Level));
            Assert.True(sequence.Recent.Holds(LotShape.Of(alone.Level)));
            Assert.True(sequence.Recent.Holds(LotShape.Of(gated.Level)));
        }

        [Fact]
        public void The_gate_compares_each_slot_with_the_window_as_the_levels_before_it_leave_it()
        {
            // The window is full before slot 0, its oldest shape slot 1's own: slot 0 pushes it out, so slot 1 is built as
            // it is alone. A gate that kept looking at the starting window would refuse slot 1's try.
            BuiltLevel one = Alone(1);

            ReadOnlyArray<PackSlot> slots = LotPackSequence.First(CampaignJam, Plans.Golden, 2, FullWindowStartingWith(one));

            Assert.Equal(
                LotText.Fingerprint(one.Level),
                LotText.Fingerprint(Assert.IsType<BuildResult.Built>(slots[1].Result).Level.Level));
        }

        [Fact]
        public void A_pack_s_first_slots_are_those_slots_built_alone_when_no_shape_repeats()
        {
            // campaign-jam slots 0-29 have no repeat, so the gate refuses no try: the pin of what the gate leaves alone.
            ReadOnlyArray<PackSlot> slots = LotPackSequence.First(CampaignJam, Plans.Golden, 30);

            Assert.Equal(30, slots.Count);
            Assert.Equal(
                Enumerable.Range(0, 30).Select(slot => Summary(slot, LotPackBuilder.Build(CampaignJam, new LevelIndex(slot), Plans.Golden))),
                slots.Select(slot => Summary(slot.Slot.Value, slot.Result)));
        }

        [Fact]
        public void A_negative_count_of_slots_is_refused()
        {
            Assert.Equal("count", Assert.Throws<ArgumentOutOfRangeException>(() => LotPackSequence.First(CampaignJam, Plans.Golden, -1)).ParamName);
            Assert.Empty(LotPackSequence.First(CampaignJam, Plans.Golden, 0));
        }

        [Fact]
        public void A_plain_rejected_slot_keeps_each_try_s_failure()
        {
            var slot = new LevelIndex(39);

            var rejected = Assert.IsType<BuildResult.Rejected>(LotPackBuilder.Build(WithAReject, slot, Plans.Golden));
            var plain = Assert.IsType<GenerateResult.Rejected>(LotGenerator.Generate(WithAReject, slot, Plans.Golden.For(slot).Plain));

            Assert.Equal(BuildFailure.PlainRejected, rejected.Reason);
            Assert.Equal(LotGenerator.TriesPerSlot, rejected.GeneratorTries.Count);
            Assert.Equal(plain.Tries, rejected.GeneratorTries);
        }

        [Fact]
        public void A_cover_rejected_slot_has_no_generator_tries()
        {
            PackId pack = PackId.Parse("cover-hunt-111160").Or(default);

            var rejected = Assert.IsType<BuildResult.Rejected>(LotPackBuilder.Build(pack, new LevelIndex(44), Plans.Golden));

            Assert.Equal(BuildFailure.CoverRejected, rejected.Reason);
            Assert.Empty(rejected.GeneratorTries);
        }

        [Fact]
        public void The_generator_version_is_one()
        {
            Assert.Equal(1, Plans.Golden.GeneratorVersion.Value);
        }

        /// <summary>Twenty shapes: <paramref name="oldest"/>'s first, then those of campaign-jam slots 2-20.</summary>
        internal static NoveltyWindow FullWindowStartingWith(BuiltLevel oldest) => Enumerable.Range(2, NoveltyWindow.Size - 1)
            .Aggregate(NoveltyWindow.Empty.With(LotShape.Of(oldest.Level)), (window, slot) => window.With(LotShape.Of(Alone(slot).Level)));

        internal static BuiltLevel Alone(int slot) =>
            Assert.IsType<BuildResult.Built>(LotPackBuilder.Build(CampaignJam, new LevelIndex(slot), Plans.Golden)).Level;

        private static string Summary(int slot, BuildResult result) => slot.ToString(CultureInfo.InvariantCulture) + " " + result switch
        {
            BuildResult.Built built => LotText.Fingerprint(built.Level.Level),
            BuildResult.Rejected rejected => rejected.Reason.ToString(),
            _ => throw new InvalidOperationException("BuildResult is a closed set."),
        };
    }
}
