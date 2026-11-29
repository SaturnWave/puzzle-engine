using System;
using System.Linq;
using PuzzleCore.Jam;
using PuzzleCore.Packs;
using PuzzleCore.Search;
using PuzzleCore.Tests.Support;
using Xunit;

namespace PuzzleCore.Tests.Jam
{
    /// <summary>
    /// The content plan as data (P10): the pc-lot-plan reader, the plan's segments and cycles, and the golden plan file,
    /// which must hold today's settings exactly (the plan's P10 gate: with today's values the generator reproduces today's
    /// packs). The golden pins check the levels it builds; this checks every slot's plan against the constants it replaced.
    /// </summary>
    public sealed class LotPlanJsonTests
    {
        private const string Valid =
            "{\"format\":\"pc-lot-plan\",\"formatVersion\":1,\"generatorVersion\":7,\"triesPerSlot\":30,"
            + "\"boards\":["
            + "{\"name\":\"small\",\"width\":5,\"height\":6,\"colours\":3,\"sets\":4,\"bays\":6,\"minSlack\":1,\"maxSlack\":3,\"vanShare\":100,\"pillars\":2,\"minBlocked\":350},"
            + "{\"name\":\"big\",\"width\":8,\"height\":7,\"colours\":5,\"sets\":8,\"bays\":5,\"minSlack\":0,\"maxSlack\":1,\"vanShare\":250,\"pillars\":3,\"minBlocked\":450}],"
            + "\"segments\":["
            + "{\"slots\":7,\"cycle\":[{\"board\":\"small\"},"
            + "{\"board\":\"big\",\"covers\":{\"count\":3,\"rung\":\"D2\",\"tags\":[\"Not\",\"Touch\"]}},"
            + "{\"board\":\"big\",\"gates\":{\"greedyAtMost\":400,\"planner3AtLeast\":500,\"planner3AtMost\":800}}]},"
            + "{\"slots\":3,\"cycle\":[{\"board\":\"small\",\"gates\":{\"planner1AtLeast\":900}},{\"board\":\"big\"}]}]}";

        private static readonly LotPlan Small = new(5, 6, Colours: 3, Sets: 4, Bays: 6, MinSlack: 1, MaxSlack: 3, VanShare: new PerMille(100), Pillars: 2, MinBlocked: new PerMille(350));

        private static readonly LotPlan Big = new(8, 7, Colours: 5, Sets: 8, Bays: 5, MinSlack: 0, MaxSlack: 1, VanShare: new PerMille(250), Pillars: 3, MinBlocked: new PerMille(450));

        [Fact]
        public void The_golden_plan_holds_today_s_settings_in_every_slot()
        {
            LotContentPlan golden = Plans.Golden;

            Assert.Equal((new GeneratorVersion(1), 20, Option.None<int>()), (golden.GeneratorVersion, golden.TriesPerSlot, golden.Length));
            foreach (int index in Enumerable.Range(0, 300).Concat(new[] { 1_000, 99_999, int.MaxValue }))
            {
                var slot = new LevelIndex(index);
                Assert.Equal(new LotSlotPlan(TodaysPlainPlan(index), TodaysCovers(index), LotGates.None), golden.For(slot));
            }
        }

        [Fact]
        public void A_plan_repeats_each_segment_s_cycle_over_its_slots_and_ends_after_its_last_segment()
        {
            LotContentPlan plan = Read(Valid);
            var covers = new CoverPlan(3, DeductionRung.D2) { TagFamilies = TagFamilies.Of(new[] { TagFamily.Not, TagFamily.Touch }).Or(TagFamilies.All) };
            var gated = new LotGates(
                greedyAtMost: Option.Some(new PerMille(400)),
                planner1AtLeast: Option.None<PerMille>(),
                planner3AtLeast: Option.Some(new PerMille(500)),
                planner3AtMost: Option.Some(new PerMille(800)));
            var novice = new LotGates(
                greedyAtMost: Option.None<PerMille>(),
                planner1AtLeast: Option.Some(new PerMille(900)),
                planner3AtLeast: Option.None<PerMille>(),
                planner3AtMost: Option.None<PerMille>());
            LotSlotPlan[] expected =
            {
                new(Small, Option.None<CoverPlan>(), LotGates.None),
                new(Big, Option.Some(covers), LotGates.None),
                new(Big, Option.None<CoverPlan>(), gated),
                new(Small, Option.None<CoverPlan>(), LotGates.None),
                new(Big, Option.Some(covers), LotGates.None),
                new(Big, Option.None<CoverPlan>(), gated),
                new(Small, Option.None<CoverPlan>(), LotGates.None),
                // The second segment starts at slot 7, which its two-entry cycle does not divide: it restarts there.
                new(Small, Option.None<CoverPlan>(), novice),
                new(Big, Option.None<CoverPlan>(), LotGates.None),
                new(Small, Option.None<CoverPlan>(), novice),
            };

            Assert.Equal((new GeneratorVersion(7), 30, Option.Some(10)), (plan.GeneratorVersion, plan.TriesPerSlot, plan.Length));
            Assert.Equal(expected, Enumerable.Range(0, 10).Select(slot => plan.For(new LevelIndex(slot))));
            Assert.True(plan.Holds(new LevelIndex(9)));
            Assert.False(plan.Holds(new LevelIndex(10)));
            Assert.Equal("slot", Assert.Throws<ArgumentOutOfRangeException>(() => plan.For(new LevelIndex(10))).ParamName);
        }

        [Fact]
        public void The_reader_takes_any_whitespace_and_member_order()
        {
            string loose = "{ \"segments\": [ { \"cycle\": [ { \"board\": \"b\" } ] } ],\n \"triesPerSlot\": 20, \"generatorVersion\": 2,\n"
                + " \"boards\": [ { \"minBlocked\": 0, \"pillars\": 0, \"vanShare\": 0, \"maxSlack\": 0, \"minSlack\": 0, \"bays\": 4,\n"
                + "   \"sets\": 2, \"colours\": 2, \"height\": 5, \"width\": 5, \"name\": \"b\" } ],\r\n \"formatVersion\": 1, \"format\": \"pc-lot-plan\" }";

            LotContentPlan plan = Read(loose);

            Assert.Equal(Option.None<int>(), plan.Length);
            Assert.Equal(new LotPlan(5, 5, 2, 2, 4, 0, 0, new PerMille(0), 0, new PerMille(0)), plan.For(new LevelIndex(12_345)).Plain);
        }

        [Theory]
        [InlineData("\"format\":\"pc-lot-plan\"", "\"format\":\"pc-pack\"", "$.format")]
        [InlineData("\"formatVersion\":1", "\"formatVersion\":\"1\"", "$.formatVersion")]
        [InlineData("\"generatorVersion\":7", "\"generatorVersion\":0", "$.generatorVersion")]
        [InlineData("\"triesPerSlot\":30", "\"triesPerSlot\":0", "$.triesPerSlot")]
        [InlineData("\"triesPerSlot\":30", "\"triesPerSlot\":1001", "$.triesPerSlot")]
        [InlineData(",\"triesPerSlot\":30", "", "$.triesPerSlot")]
        [InlineData("\"triesPerSlot\":30", "\"triesPerSlot\":30,\"extra\":1", "$.extra")]
        [InlineData("\"name\":\"small\"", "\"name\":\"Small\"", "$.boards[0].name")]
        [InlineData("\"width\":5", "\"width\":9", "$.boards[0].width")]
        [InlineData("\"height\":6", "\"height\":4", "$.boards[0].height")]
        [InlineData("\"colours\":3", "\"colours\":7", "$.boards[0].colours")]
        [InlineData("\"colours\":3", "\"colours\":1", "$.boards[0].colours")]
        [InlineData("\"sets\":4", "\"sets\":2", "$.boards[0].sets")]
        [InlineData("\"sets\":4", "\"sets\":9", "$.boards[0].sets")]
        [InlineData("\"bays\":6", "\"bays\":8", "$.boards[0].bays")]
        [InlineData("\"maxSlack\":3", "\"maxSlack\":0", "$.boards[0].maxSlack")]
        [InlineData("\"maxSlack\":3", "\"maxSlack\":4", "$.boards[0].maxSlack")]
        [InlineData("\"bays\":5,\"minSlack\":0,\"maxSlack\":1", "\"bays\":4,\"minSlack\":0,\"maxSlack\":2", "$.boards[1].maxSlack")]
        [InlineData("\"vanShare\":100", "\"vanShare\":1001", "$.boards[0].vanShare")]
        [InlineData("\"pillars\":2", "\"pillars\":7", "$.boards[0].pillars")]
        [InlineData("\"minBlocked\":350", "\"minBlocked\":-1", "$.boards[0].minBlocked")]
        [InlineData(",\"minBlocked\":350", "", "$.boards[0].minBlocked")]
        [InlineData("\"minBlocked\":350}", "\"minBlocked\":350,\"kind\":\"x\"}", "$.boards[0].kind")]
        [InlineData("\"name\":\"big\"", "\"name\":\"small\"", "$.boards[1].name")]
        [InlineData("\"minBlocked\":450}]", "\"minBlocked\":450},{\"name\":\"spare\",\"width\":5,\"height\":5,\"colours\":2,\"sets\":2,\"bays\":4,\"minSlack\":0,\"maxSlack\":0,\"vanShare\":0,\"pillars\":0,\"minBlocked\":0}]", "$.boards[2].name")]
        [InlineData("\"cycle\":[{\"board\":\"small\"}", "\"cycle\":[{\"board\":\"tiny\"}", "$.segments[0].cycle[0].board")]
        [InlineData("\"cycle\":[{\"board\":\"small\"}", "\"cycle\":[{\"board\":\"small\",\"label\":\"Hard\"}", "$.segments[0].cycle[0].label")]
        [InlineData("{\"slots\":7,", "{", "$.segments[0].slots")]
        [InlineData("\"slots\":3", "\"slots\":0", "$.segments[1].slots")]
        [InlineData("\"slots\":3", "\"slots\":100001", "$.segments[1].slots")]
        [InlineData("\"slots\":3", "\"slots\":1", "$.segments[1].cycle")]
        [InlineData("\"slots\":3,\"cycle\":[{\"board\":\"small\",\"gates\":{\"planner1AtLeast\":900}},{\"board\":\"big\"}]", "\"slots\":3,\"cycle\":[]", "$.segments[1].cycle")]
        [InlineData("\"slots\":3,", "\"slots\":3,\"kind\":1,", "$.segments[1].kind")]
        [InlineData("\"count\":3", "\"count\":6", "$.segments[0].cycle[1].covers.count")]
        [InlineData("\"count\":3", "\"count\":1", "$.segments[0].cycle[1].covers.count")]
        [InlineData("\"rung\":\"D2\"", "\"rung\":\"D4\"", "$.segments[0].cycle[1].covers.rung")]
        [InlineData("[\"Not\",\"Touch\"]", "[\"Not\",\"Maybe\"]", "$.segments[0].cycle[1].covers.tags[1]")]
        [InlineData("[\"Not\",\"Touch\"]", "[\"Not\",\"Not\"]", "$.segments[0].cycle[1].covers.tags[1]")]
        [InlineData("[\"Not\",\"Touch\"]", "[1]", "$.segments[0].cycle[1].covers.tags[0]")]
        [InlineData("[\"Not\",\"Touch\"]", "[]", "$.segments[0].cycle[1].covers.tags")]
        [InlineData(",\"tags\":[\"Not\",\"Touch\"]", "", "$.segments[0].cycle[1].covers.tags")]
        [InlineData("\"rung\":\"D2\",", "\"rung\":\"D2\",\"extra\":1,", "$.segments[0].cycle[1].covers.extra")]
        [InlineData("\"covers\":{\"count\":3,\"rung\":\"D2\",\"tags\":[\"Not\",\"Touch\"]}", "\"covers\":3", "$.segments[0].cycle[1].covers")]
        [InlineData("\"greedyAtMost\":400", "\"greedyAtMost\":1001", "$.segments[0].cycle[2].gates.greedyAtMost")]
        [InlineData("\"planner3AtLeast\":500", "\"planner3AtLeast\":900", "$.segments[0].cycle[2].gates.planner3AtMost")]
        [InlineData("{\"greedyAtMost\":400,\"planner3AtLeast\":500,\"planner3AtMost\":800}", "{}", "$.segments[0].cycle[2].gates")]
        [InlineData("\"greedyAtMost\":400,", "\"greedyAtMost\":400,\"expertAtLeast\":1000,", "$.segments[0].cycle[2].gates.expertAtLeast")]
        [InlineData("{\"planner1AtLeast\":900}", "{\"planner1AtLeast\":-5}", "$.segments[1].cycle[0].gates.planner1AtLeast")]
        public void A_mistake_is_reported_at_its_json_path(string from, string to, string path)
        {
            Assert.Contains(from, Valid, StringComparison.Ordinal);
            string text = Valid.Replace(from, to, StringComparison.Ordinal);

            var invalid = Assert.IsType<LotPlanReadResult.Invalid>(LotPlanJson.Read(text));

            Assert.Equal(path, invalid.Problems[0].Path);
        }

        [Theory]
        [InlineData("{\"planner1AtLeast\":-5}")]
        [InlineData("{\"planner1AtLeast\":\"900\"}")]
        public void A_wrong_limit_is_its_own_one_problem(string gates)
        {
            string text = Valid.Replace("{\"planner1AtLeast\":900}", gates, StringComparison.Ordinal);

            var invalid = Assert.IsType<LotPlanReadResult.Invalid>(LotPlanJson.Read(text));

            Assert.Equal("$.segments[1].cycle[0].gates.planner1AtLeast", Assert.Single(invalid.Problems).Path);
        }

        [Fact]
        public void A_band_may_be_one_value_wide()
        {
            string text = Valid.Replace("\"planner3AtLeast\":500", "\"planner3AtLeast\":800", StringComparison.Ordinal);

            LotGates gates = Read(text).For(new LevelIndex(2)).Gates;

            Assert.Equal((Option.Some(new PerMille(800)), Option.Some(new PerMille(800))), (gates.Planner3AtLeast, gates.Planner3AtMost));
        }

        [Fact]
        public void An_entry_naming_a_board_with_a_wrong_value_adds_no_problem_of_its_own()
        {
            string text = Valid.Replace("\"width\":5", "\"width\":9", StringComparison.Ordinal);

            var invalid = Assert.IsType<LotPlanReadResult.Invalid>(LotPlanJson.Read(text));

            Assert.Equal(new[] { "$.boards[0].width" }, invalid.Problems.Select(problem => problem.Path));
        }

        [Fact]
        public void A_cycle_whose_one_entry_names_a_board_with_a_wrong_value_is_one_problem_and_no_throw()
        {
            string text = "{\"format\":\"pc-lot-plan\",\"formatVersion\":1,\"generatorVersion\":2,\"triesPerSlot\":20,"
                + "\"boards\":[{\"name\":\"b\",\"width\":9,\"height\":5,\"colours\":2,\"sets\":2,\"bays\":4,\"minSlack\":0,\"maxSlack\":0,\"vanShare\":0,\"pillars\":0,\"minBlocked\":0}],"
                + "\"segments\":[{\"cycle\":[{\"board\":\"b\"}]}]}";

            var invalid = Assert.IsType<LotPlanReadResult.Invalid>(LotPlanJson.Read(text));

            Assert.Equal(new[] { "$.boards[0].width" }, invalid.Problems.Select(problem => problem.Path));
        }

        [Fact]
        public void A_board_with_a_bad_name_is_left_out_so_the_entries_naming_it_find_none()
        {
            string text = Valid.Replace("\"name\":\"small\"", "\"name\":\"Small\"", StringComparison.Ordinal);

            var invalid = Assert.IsType<LotPlanReadResult.Invalid>(LotPlanJson.Read(text));

            Assert.Equal(
                new[] { "$.boards[0].name", "$.segments[0].cycle[0].board", "$.segments[1].cycle[0].board" },
                invalid.Problems.Select(problem => problem.Path));
        }

        [Fact]
        public void A_plan_without_segments_says_so_before_its_unused_boards()
        {
            string text = string.Concat(Valid.AsSpan(0, Valid.IndexOf("\"segments\"", StringComparison.Ordinal)), "\"segments\":[]}");

            var invalid = Assert.IsType<LotPlanReadResult.Invalid>(LotPlanJson.Read(text));

            Assert.Equal(new[] { "$.segments", "$.boards[0].name", "$.boards[1].name" }, invalid.Problems.Select(problem => problem.Path));
        }

        [Theory]
        [InlineData("not json", "$")]
        [InlineData("[]", "$")]
        [InlineData("{\"format\":\"pc-lot-plan\"}", "$.formatVersion")]
        public void Text_that_is_not_a_plan_object_is_one_problem(string text, string path)
        {
            var invalid = Assert.IsType<LotPlanReadResult.Invalid>(LotPlanJson.Read(text));

            Assert.Equal(path, Assert.Single(invalid.Problems).Path);
        }

        [Fact]
        public void Another_format_version_is_not_read()
        {
            string text = Valid.Replace("\"formatVersion\":1", "\"formatVersion\":2", StringComparison.Ordinal);

            Assert.IsType<LotPlanReadResult.UnsupportedVersion>(LotPlanJson.Read(text));
        }

        [Fact]
        public void The_reader_never_throws_on_any_cut_of_a_plan()
        {
            for (int length = 0; length < Valid.Length; length++)
            {
                Assert.IsType<LotPlanReadResult.Invalid>(LotPlanJson.Read(Valid.Substring(0, length)));
            }
        }

        [Fact]
        public void A_plan_and_its_segments_refuse_what_the_reader_reports()
        {
            var one = ReadOnlyArray.Of(new LotSlotPlan(Small, Option.None<CoverPlan>(), LotGates.None));
            var endless = new LotSegment(Option.None<int>(), one);
            var five = new LotSegment(Option.Some(5), one);

            Assert.Equal("slots", Assert.Throws<ArgumentOutOfRangeException>(() => new LotSegment(Option.Some(0), one)).ParamName);
            Assert.Equal("cycle", Assert.Throws<ArgumentException>(() => new LotSegment(Option.Some(1), ReadOnlyArray.Empty<LotSlotPlan>())).ParamName);
            Assert.Equal("triesPerSlot", Assert.Throws<ArgumentOutOfRangeException>(() => new LotContentPlan(new GeneratorVersion(1), 0, ReadOnlyArray.Of(five))).ParamName);
            Assert.Equal("segments", Assert.Throws<ArgumentException>(() => new LotContentPlan(new GeneratorVersion(1), 1, ReadOnlyArray.Empty<LotSegment>())).ParamName);
            Assert.Equal("segments", Assert.Throws<ArgumentException>(() => new LotContentPlan(new GeneratorVersion(1), 1, ReadOnlyArray.Of(endless, five))).ParamName);
            Assert.Equal(Option.Some(10), new LotContentPlan(new GeneratorVersion(1), 1, ReadOnlyArray.Of(five, five)).Length);
        }

        private static LotContentPlan Read(string text) => Assert.IsType<LotPlanReadResult.Read>(LotPlanJson.Read(text)).Plan;

        /// <summary>The content plan's rows as the code held them before P10 (LotContentPlan.For, commit 58dd6bf).</summary>
        private static LotPlan TodaysPlainPlan(int index)
        {
            if (index < 5)
            {
                return new LotPlan(5, 5, Colours: 3, Sets: 3, Bays: 5, MinSlack: 1, MaxSlack: 2, VanShare: new PerMille(0), Pillars: 0, MinBlocked: new PerMille(300));
            }

            if (index < 15)
            {
                return new LotPlan(6, 6, Colours: 3, Sets: 4, Bays: 5, MinSlack: 1, MaxSlack: 2, VanShare: new PerMille(150), Pillars: 1, MinBlocked: new PerMille(400));
            }

            if (index < 30)
            {
                return new LotPlan(7, 7, Colours: 4, Sets: 5, Bays: 5, MinSlack: 0, MaxSlack: 1, VanShare: new PerMille(200), Pillars: 2, MinBlocked: new PerMille(500));
            }

            return new LotPlan(8, 8, Colours: 5, Sets: 7, Bays: 5, MinSlack: 0, MaxSlack: 1, VanShare: new PerMille(250), Pillars: 3, MinBlocked: new PerMille(450));
        }

        /// <summary>The covered slots as the code held them before P10 (LotContentPlan.CoversFor, commit 58dd6bf), every family allowed.</summary>
        private static Option<CoverPlan> TodaysCovers(int index)
        {
            bool isCovered = index >= 20 && index % 5 == 4;
            if (!isCovered)
            {
                return Option.None<CoverPlan>();
            }

            if (index < 40)
            {
                return Option.Some(new CoverPlan(2, DeductionRung.D1));
            }

            return index < 60 ? Option.Some(new CoverPlan(3, DeductionRung.D2)) : Option.Some(new CoverPlan(4, DeductionRung.D3));
        }
    }
}
