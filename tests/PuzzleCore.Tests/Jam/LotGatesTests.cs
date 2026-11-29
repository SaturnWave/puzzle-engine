using System;
using System.Collections.Generic;
using System.Linq;
using PuzzleCore.Jam;
using PuzzleCore.Packs;
using PuzzleCore.Randomness;
using PuzzleCore.Search;
using PuzzleCore.Tests.Support;
using Xunit;

namespace PuzzleCore.Tests.Jam
{
    /// <summary>
    /// The bot gates (P10): which limit a level breaks, which bots are asked and in what order, and how the pack builder
    /// treats a refused level (a failed try, then the next try) with scripted bots in place of PuzzleCore.Gen's.
    /// </summary>
    public sealed class LotGatesTests
    {
        private static readonly PackId Pack = PackId.Parse("gate-test").Or(default);

        private static readonly LevelIndex Slot = new(7);

        [Fact]
        public void A_slot_without_gates_asks_no_bot()
        {
            var bots = new ScriptedBots();

            Assert.Equal(Option.None<TryFailure>(), LotGates.None.FirstFailure(bots, Pack, Slot, AnyLevel()));
            Assert.True(LotGates.None.IsNone);
            Assert.Empty(bots.Asked);
        }

        [Theory]
        [InlineData(500, 500, null)]
        [InlineData(500, 501, TryFailure.GreedyAboveCap)]
        public void The_greedy_cap_lets_greedy_win_up_to_it(int cap, int won, TryFailure? failure)
        {
            var bots = new ScriptedBots { [GatedBot.Greedy] = won };
            LotGates gates = Gates(greedyAtMost: cap);

            Assert.Equal(OptionOf(failure), gates.FirstFailure(bots, Pack, Slot, AnyLevel()));
            Assert.Equal(new[] { GatedBot.Greedy }, bots.Asked);
        }

        [Theory]
        [InlineData(800, 800, null)]
        [InlineData(800, 799, TryFailure.Planner1BelowFloor)]
        public void The_novice_floor_needs_planner1_to_win_at_least_that_often(int floor, int won, TryFailure? failure)
        {
            var bots = new ScriptedBots { [GatedBot.Planner1] = won };

            Assert.Equal(OptionOf(failure), Gates(planner1AtLeast: floor).FirstFailure(bots, Pack, Slot, AnyLevel()));
        }

        [Theory]
        [InlineData(499, TryFailure.Planner3BelowBand)]
        [InlineData(500, null)]
        [InlineData(800, null)]
        [InlineData(801, TryFailure.Planner3AboveBand)]
        public void Planner3_s_band_holds_both_its_ends(int won, TryFailure? failure)
        {
            var bots = new ScriptedBots { [GatedBot.Planner3] = won };
            LotGates band = Gates(planner3AtLeast: 500, planner3AtMost: 800);

            Assert.Equal(OptionOf(failure), band.FirstFailure(bots, Pack, Slot, AnyLevel()));
            Assert.Equal(new[] { GatedBot.Planner3 }, bots.Asked);
        }

        [Fact]
        public void A_one_sided_band_checks_only_its_side()
        {
            var bots = new ScriptedBots { [GatedBot.Planner3] = 1000 };

            Assert.False(Gates(planner3AtLeast: 600).FirstFailure(bots, Pack, Slot, AnyLevel()).HasValue);
            bots[GatedBot.Planner3] = 0;
            Assert.False(Gates(planner3AtMost: 600).FirstFailure(bots, Pack, Slot, AnyLevel()).HasValue);
        }

        [Fact]
        public void The_cheapest_bot_goes_first_and_a_broken_limit_stops_the_asking()
        {
            var passes = new ScriptedBots { [GatedBot.Greedy] = 100, [GatedBot.Planner1] = 900, [GatedBot.Planner3] = 700 };
            var greedyBreaks = new ScriptedBots { [GatedBot.Greedy] = 600, [GatedBot.Planner1] = 900, [GatedBot.Planner3] = 700 };
            var noviceBreaks = new ScriptedBots { [GatedBot.Greedy] = 100, [GatedBot.Planner1] = 100, [GatedBot.Planner3] = 700 };
            LotGates all = Gates(greedyAtMost: 500, planner1AtLeast: 800, planner3AtLeast: 500, planner3AtMost: 800);

            Assert.False(all.FirstFailure(passes, Pack, Slot, AnyLevel()).HasValue);
            Assert.Equal(new[] { GatedBot.Greedy, GatedBot.Planner1, GatedBot.Planner3 }, passes.Asked);
            Assert.Equal(Option.Some(TryFailure.GreedyAboveCap), all.FirstFailure(greedyBreaks, Pack, Slot, AnyLevel()));
            Assert.Equal(new[] { GatedBot.Greedy }, greedyBreaks.Asked);
            Assert.Equal(Option.Some(TryFailure.Planner1BelowFloor), all.FirstFailure(noviceBreaks, Pack, Slot, AnyLevel()));
            Assert.Equal(new[] { GatedBot.Greedy, GatedBot.Planner1 }, noviceBreaks.Asked);
        }

        [Fact]
        public void The_bots_hear_the_pack_the_slot_and_the_level()
        {
            var bots = new ScriptedBots { [GatedBot.Greedy] = 0 };
            BuiltLevel level = AnyLevel();

            Gates(greedyAtMost: 500).FirstFailure(bots, Pack, Slot, level);

            Assert.Equal((Pack, Slot, level), Assert.Single(bots.Heard));
        }

        [Fact]
        public void A_band_that_ends_below_its_start_is_refused()
        {
            Assert.Equal("planner3AtMost", Assert.Throws<ArgumentException>(() => Gates(planner3AtLeast: 600, planner3AtMost: 599)).ParamName);
            Assert.False(Gates(planner3AtLeast: 600, planner3AtMost: 600).IsNone);
        }

        [Fact]
        public void A_builder_without_bots_refuses_a_gated_slot_by_name()
        {
            string message = Assert.Throws<InvalidOperationException>(() => NoGateBots.Instance.WonPerMille(GatedBot.Greedy, Pack, Slot, AnyLevel())).Message;

            Assert.Contains("Slot 7 of gate-test has bot gates", message, StringComparison.Ordinal);
        }

        [Fact]
        public void A_refused_level_is_a_failed_try_and_the_next_try_builds()
        {
            LotPlan plain = Plans.Golden.For(new LevelIndex(40)).Plain;
            List<GeneratedLot> built = BuiltTries(plain, LotGenerator.TriesPerSlot);
            var bots = new ScriptedBots();
            bots.Queue(GatedBot.Greedy, 900, 900, 100);
            var slot = new LotSlotPlan(plain, Option.None<CoverPlan>(), Gates(greedyAtMost: 500));

            var result = Assert.IsType<BuildResult.Built>(LotPackBuilder.Build(Pack, Slot, slot, LotGenerator.TriesPerSlot, NoveltyWindow.Empty, bots));

            Assert.True(built.Count >= 3);
            Assert.Equal(LotText.Write(built[2].Level), LotText.Write(result.Level.Level));
            Assert.Equal(3, bots.Asked.Count);
        }

        [Fact]
        public void A_slot_whose_every_level_the_gates_refuse_lists_each_try()
        {
            LotPlan plain = Plans.Golden.For(new LevelIndex(40)).Plain;
            const int Tries = 12;
            List<GeneratedLot> built = BuiltTries(plain, Tries);
            var slot = new LotSlotPlan(plain, Option.None<CoverPlan>(), Gates(planner3AtLeast: 1000));
            var bots = new ScriptedBots { [GatedBot.Planner3] = 999 };

            var rejected = Assert.IsType<BuildResult.Rejected>(LotPackBuilder.Build(Pack, Slot, slot, Tries, NoveltyWindow.Empty, bots));

            Assert.Equal(BuildFailure.GatesRejected, rejected.Reason);
            Assert.Equal(Tries, rejected.GeneratorTries.Count);
            Assert.Equal(built.Count, rejected.GeneratorTries.Count(failure => failure == TryFailure.Planner3BelowBand));
            Assert.Equal(built.Count, bots.Asked.Count);
        }

        [Fact]
        public void With_no_gates_the_slot_is_the_build_before_p10()
        {
            var bots = new ScriptedBots();
            foreach (int index in new[] { 0, 24, 44, 62, 64 })
            {
                var slot = new LevelIndex(index);
                LotSlotPlan plan = Plans.Golden.For(slot);

                BuildResult gated = LotPackBuilder.Build(Pack, slot, plan, Plans.Golden.TriesPerSlot, NoveltyWindow.Empty, bots);
                BuildResult explicitly = LotPackBuilder.Build(Pack, slot, plan.Plain, plan.Covers, NoveltyWindow.Empty);

                Assert.Equal(TextOf(explicitly), TextOf(gated));
            }

            Assert.Empty(bots.Asked);
        }

        [Fact]
        public void A_cover_rejection_ends_the_slot_before_any_gate()
        {
            // cover-hunt-111160's slot 44 is the one CoverRejected slot a scan of 16,064 covered slots found (P4).
            PackId hunted = PackId.Parse("cover-hunt-111160").Or(default);
            var slot = new LevelIndex(44);
            LotSlotPlan plan = Plans.Golden.For(slot) with { Gates = Gates(greedyAtMost: 0) };
            var bots = new ScriptedBots { [GatedBot.Greedy] = 1000 };

            BuildResult result = LotPackBuilder.Build(hunted, slot, plan, Plans.Golden.TriesPerSlot, NoveltyWindow.Empty, bots);

            Assert.Equal(BuildFailure.CoverRejected, Assert.IsType<BuildResult.Rejected>(result).Reason);
            Assert.Empty(bots.Asked);
        }

        [Fact]
        public void A_plain_reject_reached_no_gate_and_stays_a_plain_reject()
        {
            // campaign-jam's slot 62 fails every try before the gates (HANDOFF.md §5).
            PackId campaign = PackId.Parse("campaign-jam").Or(default);
            var slot = new LevelIndex(62);
            LotSlotPlan plan = Plans.Golden.For(slot) with { Gates = Gates(greedyAtMost: 0) };
            var bots = new ScriptedBots { [GatedBot.Greedy] = 1000 };

            var rejected = Assert.IsType<BuildResult.Rejected>(LotPackBuilder.Build(campaign, slot, plan, Plans.Golden.TriesPerSlot, NoveltyWindow.Empty, bots));

            Assert.Equal(BuildFailure.PlainRejected, rejected.Reason);
            Assert.Empty(bots.Asked);
        }

        [Fact]
        public void A_sequence_without_bots_refuses_a_gated_plan_at_its_first_gated_slot()
        {
            LotContentPlan gated = PlanWith(Gates(greedyAtMost: 900));

            Assert.Throws<InvalidOperationException>(() => LotPackSequence.First(Pack, gated, 1));
        }

        [Fact]
        public void The_plan_s_tries_per_slot_are_the_slot_s_tries()
        {
            LotContentPlan plan = PlanWith(Gates(planner3AtLeast: 1000), triesPerSlot: 3);

            var rejected = Assert.IsType<BuildResult.Rejected>(LotPackBuilder.Build(Pack, new LevelIndex(0), plan, NoveltyWindow.Empty, new ScriptedBots { [GatedBot.Planner3] = 0 }));

            Assert.Equal(3, rejected.GeneratorTries.Count);
        }

        [Fact]
        public void The_tries_are_made_only_as_they_are_asked_for()
        {
            LotPlan plain = Plans.Golden.For(new LevelIndex(40)).Plain;
            LotTry first = LotGenerator.Tries(Pack, Slot, plain, NoveltyWindow.Empty, int.MaxValue).First();
            var generated = Assert.IsType<GenerateResult.Generated>(LotGenerator.Generate(Pack, Slot, plain));

            Assert.Equal(TextOrFailure(new LotTry.Built(generated.Lot)), TextOrFailure(LotGenerator.Tries(Pack, Slot, plain, NoveltyWindow.Empty, LotGenerator.TriesPerSlot).First(attempt => attempt is LotTry.Built)));
            Assert.NotNull(first);
        }

        private static LotGates Gates(int? greedyAtMost = null, int? planner1AtLeast = null, int? planner3AtLeast = null, int? planner3AtMost = null) => new(
            greedyAtMost: PerMilleOf(greedyAtMost),
            planner1AtLeast: PerMilleOf(planner1AtLeast),
            planner3AtLeast: PerMilleOf(planner3AtLeast),
            planner3AtMost: PerMilleOf(planner3AtMost));

        private static Option<PerMille> PerMilleOf(int? value) => value is int perMille ? Option.Some(new PerMille(perMille)) : Option.None<PerMille>();

        private static Option<TryFailure> OptionOf(TryFailure? failure) => failure is TryFailure known ? Option.Some(known) : Option.None<TryFailure>();

        private static LotContentPlan PlanWith(LotGates gates, int triesPerSlot = 20)
        {
            var entry = new LotSlotPlan(Plans.Golden.For(new LevelIndex(0)).Plain, Option.None<CoverPlan>(), gates);
            return new LotContentPlan(new GeneratorVersion(9), triesPerSlot, ReadOnlyArray.Of(new LotSegment(Option.None<int>(), ReadOnlyArray.Of(entry))));
        }

        private static List<GeneratedLot> BuiltTries(LotPlan plain, int count) =>
            LotGenerator.Tries(Pack, Slot, plain, NoveltyWindow.Empty, count).OfType<LotTry.Built>().Select(attempt => attempt.Lot).ToList();

        private static BuiltLevel AnyLevel() => Assert.IsType<BuildResult.Built>(LotPackBuilder.Build(Pack, new LevelIndex(0), Plans.Golden)).Level;

        private static string TextOf(BuildResult result) => result switch
        {
            BuildResult.Built built => LotText.Write(built.Level.Level),
            BuildResult.Rejected rejected => "REJECTED " + rejected.Reason.ToString() + " " + string.Join(";", rejected.GeneratorTries),
            _ => throw new ArgumentOutOfRangeException(nameof(result)),
        };

        private static string TextOrFailure(LotTry attempt) => attempt switch
        {
            LotTry.Built built => LotText.Write(built.Lot.Level) + " tries=" + built.Lot.Tries.ToString(System.Globalization.CultureInfo.InvariantCulture),
            LotTry.Failed failed => failed.Reason.ToString(),
            _ => throw new ArgumentOutOfRangeException(nameof(attempt)),
        };

        /// <summary>Bots that answer what the test sets, per bot or in a queue, and remember who was asked about what.</summary>
        private sealed class ScriptedBots : ILotGateBots
        {
            private readonly Dictionary<GatedBot, int> _fixed = new();
            private readonly Dictionary<GatedBot, Queue<int>> _queued = new();

            public List<GatedBot> Asked { get; } = new();

            public List<(PackId, LevelIndex, BuiltLevel)> Heard { get; } = new();

            public int this[GatedBot bot]
            {
                set => _fixed[bot] = value;
            }

            public void Queue(GatedBot bot, params int[] answers) => _queued[bot] = new Queue<int>(answers);

            public PerMille WonPerMille(GatedBot bot, PackId pack, LevelIndex slot, BuiltLevel level)
            {
                Asked.Add(bot);
                Heard.Add((pack, slot, level));
                int answer = _queued.TryGetValue(bot, out Queue<int>? queue) && queue.Count > 0 ? queue.Dequeue() : _fixed[bot];
                return new PerMille(answer);
            }
        }
    }
}
