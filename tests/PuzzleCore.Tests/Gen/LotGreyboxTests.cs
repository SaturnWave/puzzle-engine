using System;
using System.Globalization;
using System.Linq;
using PuzzleCore.Bot.Jam;
using PuzzleCore.Gen;
using PuzzleCore.Jam;
using PuzzleCore.Packs;
using PuzzleCore.Randomness;
using PuzzleCore.Search;
using PuzzleCore.Tests.Support;
using Xunit;

namespace PuzzleCore.Tests.Gen
{
    /// <summary>
    /// The greybox build (P12, Q88) on the committed plan: each candidate's plain twin is its covered level without covers
    /// or tags and its figures are the twin's sim runs; the forms play the same warm-up, then each couple's boards in order,
    /// form A covering the first and form B the second; each form is a pack of its own, graded in its own slots. A build
    /// that leaves out a warm-up slot, or a couple whose slots build other than three candidates, makes no forms.
    /// </summary>
    public sealed class LotGreyboxTests
    {
        private static readonly LotGates RefuseAll = new(
            greedyAtMost: Option.Some(new PerMille(0)),
            planner1AtLeast: Option.None<PerMille>(),
            planner3AtLeast: Option.None<PerMille>(),
            planner3AtMost: Option.None<PerMille>());

        [Fact]
        public void Each_candidate_s_plain_twin_is_its_covered_level_without_covers_or_tags()
        {
            foreach (GreyboxCandidate candidate in CommittedGreybox.Build.Couples.SelectMany(couple => couple.Candidates))
            {
                Assert.True(candidate.Covered.Level.IsCoveredLevel);
                Assert.False(candidate.Plain.Level.IsCoveredLevel);
                Assert.Equal(WithoutCovers(LotText.Write(candidate.Covered.Level)), LotText.Write(candidate.Plain.Level));
                Assert.Equal((candidate.Covered.PeakPar, candidate.Covered.ParPath), (candidate.Plain.PeakPar, candidate.Plain.ParPath));
                Assert.True(candidate.Covered.Deduction.HasValue);
                Assert.False(candidate.Plain.Deduction.HasValue);
            }
        }

        [Fact]
        public void A_candidate_s_figures_are_its_plain_twin_s_sim_runs_under_the_build_s_pack_and_slot()
        {
            foreach (GreyboxCandidate candidate in CommittedGreybox.Build.Couples[0].Candidates)
            {
                Assert.Equal(LotSim.WonPerMille(CommittedGreybox.Pack, candidate.Slot, candidate.Plain, LotBots.Greedy, new WorkerCount(1)), candidate.TwinGreedy);
                Assert.Equal(LotSim.WonPerMille(CommittedGreybox.Pack, candidate.Slot, candidate.Plain, LotBots.Planner3, new WorkerCount(1)), candidate.TwinPlanner3);
            }
        }

        [Fact]
        public void Form_a_covers_each_couple_s_first_board_and_form_b_its_second()
        {
            GreyboxBuild build = CommittedGreybox.Build;
            BuiltLevel[] formA = build.LevelsOf(GreyboxForm.A).ToArray();
            BuiltLevel[] formB = build.LevelsOf(GreyboxForm.B).ToArray();

            Assert.Equal(91, build.FormLength);
            Assert.Equal(build.FormLength, formA.Length);
            Assert.Equal(build.WarmUp, formA.Take(11));
            Assert.Equal(build.WarmUp, formB.Take(11));
            for (int index = 0; index < build.Couples.Count; index++)
            {
                GreyboxCouple couple = build.Couples[index];
                int first = 11 + (2 * index);
                Assert.Same(couple.First.Covered, formA[first]);
                Assert.Same(couple.Second.Plain, formA[first + 1]);
                Assert.Same(couple.First.Plain, formB[first]);
                Assert.Same(couple.Second.Covered, formB[first + 1]);
            }
        }

        [Fact]
        public void Each_form_is_a_pack_of_its_own_with_its_levels_graded_in_its_own_slots()
        {
            foreach (GreyboxForm form in GreyboxBuild.Forms)
            {
                GradedLotPack pack = CommittedGreybox.GradedForm(form);
                BuiltLevel[] levels = CommittedGreybox.Build.LevelsOf(form).ToArray();

                Assert.Equal(CommittedGreybox.FormPack(form), pack.Pack);
                Assert.Equal(CommittedGreybox.Plan.Content.GeneratorVersion, pack.GeneratorVersion);
                Assert.Empty(pack.Rejected);
                Assert.Equal(Enumerable.Range(0, levels.Length), pack.Levels.Select(lot => lot.Slot.Value));
                Assert.Equal(levels, pack.Levels.Select(lot => lot.Built));
                Assert.Equal(
                    levels.Select(level => level.Level.IsCoveredLevel ? LevelKind.Think : LevelKind.Plan),
                    pack.Levels.Select(lot => lot.Grade.Kind));
                foreach (int slot in new[] { 0, 11, 12 })
                {
                    Assert.Equal(LotGrades.Of(levels[slot], pack.Pack, new LevelIndex(slot)), pack.Levels[slot].Grade);
                }
            }
        }

        [Fact]
        public void After_the_warm_up_each_form_alternates_covered_and_plain_levels_from_its_own_end()
        {
            Assert.Equal(
                Enumerable.Range(0, 80).Select(index => index % 2 == 0),
                CommittedGreybox.Build.LevelsOf(GreyboxForm.A).Skip(11).Select(level => level.Level.IsCoveredLevel));
            Assert.Equal(
                Enumerable.Range(0, 80).Select(index => index % 2 == 1),
                CommittedGreybox.Build.LevelsOf(GreyboxForm.B).Skip(11).Select(level => level.Level.IsCoveredLevel));
        }

        [Fact]
        public void A_build_that_leaves_out_a_warm_up_slot_makes_no_forms()
        {
            // The refusing gates turn away any level Greedy ever wins, so warm-up slot 10 runs out of its tries; couple 0 has
            // no gates and builds its three candidates.
            GreyboxPlan plan = SmallPlan((10, Plain), (1, Plain with { Gates = RefuseAll }), (3, Covered));

            var result = Assert.IsType<GreyboxResult.Misfit>(LotGreybox.Build(PackId.Parse("greybox-misfit").Or(default), plan, new WorkerCount(2)));

            RejectedSlot warmUp = Assert.Single(result.WarmUpRejected);
            Assert.Equal((10, BuildFailure.GatesRejected), (warmUp.Slot.Value, warmUp.Rejection.Reason));
            Assert.Empty(result.MisfitCouples);
        }

        [Fact]
        public void A_couple_whose_slots_build_other_than_three_candidates_makes_no_forms()
        {
            // Couple 0 builds its three, couple 1 all four of its slots, and couple 2's refusing gates leave it short: they
            // turn away any level Greedy ever wins, which a covered level Greedy never wins can still pass.
            GreyboxPlan plan = SmallPlan((11, Plain), (3, Covered), (4, Covered), (3, Covered with { Gates = RefuseAll }));

            var result = Assert.IsType<GreyboxResult.Misfit>(LotGreybox.Build(PackId.Parse("greybox-misfit").Or(default), plan, new WorkerCount(2)));

            Assert.Empty(result.WarmUpRejected);
            Assert.Equal(2, result.MisfitCouples.Count);
            Assert.Equal(new CoupleMisfit(Couple: 1, Slots: new SlotRun(new LevelIndex(14), 4), CandidatesBuilt: 4), result.MisfitCouples[0]);
            Assert.Equal((2, new SlotRun(new LevelIndex(18), 3)), (result.MisfitCouples[1].Couple, result.MisfitCouples[1].Slots));
            Assert.True(result.MisfitCouples[1].CandidatesBuilt < 3, "couple 2 built " + result.MisfitCouples[1].CandidatesBuilt.ToString(CultureInfo.InvariantCulture) + " candidates");
        }

        [Fact]
        public void The_pack_id_must_leave_room_for_the_forms_level_ids()
        {
            // 58 characters: the build's ids {packId}-0135 fit in 64, the forms' {packId}-a-0090 do not.
            PackId longPack = PackId.Parse(new string('g', 58)).Or(default);

            Assert.True(LotGrading.HasRoomForIds(longPack, CommittedGreybox.Plan.Length));
            Assert.False(LotGreybox.HasRoomForIds(longPack, CommittedGreybox.Plan));
            Assert.Throws<ArgumentException>("pack", () => LotGreybox.Build(longPack, CommittedGreybox.Plan, new WorkerCount(1)));
        }

        [Fact]
        public void A_build_has_the_whole_warm_up_and_at_least_one_couple()
        {
            BuiltLevel level = CommittedGreybox.Build.WarmUp[0];
            GreyboxCouple couple = CommittedGreybox.Build.Couples[0];
            var version = new GeneratorVersion(4);

            Assert.Throws<ArgumentException>("warmUp", () => new GreyboxBuild(CommittedGreybox.Pack, version, Enumerable.Repeat(level, 10), new[] { couple }));
            Assert.Throws<ArgumentException>("couples", () => new GreyboxBuild(CommittedGreybox.Pack, version, Enumerable.Repeat(level, 11), Array.Empty<GreyboxCouple>()));
            Assert.Throws<ArgumentException>("pack", () => new GreyboxBuild(PackId.Parse(new string('g', 61)).Or(default), version, Enumerable.Repeat(level, 11), new[] { couple }));
        }

        /// <summary>
        /// A greybox plan of one-entry segments with these slot counts, from the golden plan's first slot and its first
        /// covered slot (no bot gates of their own), with the golden plan's tries.
        /// </summary>
        private static GreyboxPlan SmallPlan(params (int Slots, LotSlotPlan Entry)[] segments)
        {
            var content = new LotContentPlan(
                new GeneratorVersion(1),
                Plans.Golden.TriesPerSlot,
                ReadOnlyArray.CopyOf(segments.Select(segment => new LotSegment(Option.Some(segment.Slots), ReadOnlyArray.Of(segment.Entry)))));
            return Assert.IsType<GreyboxPlanResult.Read>(GreyboxPlan.Of(content)).Plan;
        }

        private static LotSlotPlan Plain => Plans.Golden.For(new LevelIndex(0));

        private static LotSlotPlan Covered =>
            Enumerable.Range(0, 100).Select(slot => Plans.Golden.For(new LevelIndex(slot))).First(entry => entry.Covers.HasValue);

        /// <summary>The level's text with its covers and tags lines emptied.</summary>
        private static string WithoutCovers(string text) => string.Join("\n", text.Split('\n').Select(line =>
            line.StartsWith("covers=", StringComparison.Ordinal) ? "covers="
            : line.StartsWith("clues=", StringComparison.Ordinal) ? "clues="
            : line));
    }
}
