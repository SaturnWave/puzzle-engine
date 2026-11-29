using System.Linq;
using PuzzleCore.Jam;
using PuzzleCore.Randomness;
using PuzzleCore.Search;
using PuzzleCore.Tests.Support;
using Xunit;

namespace PuzzleCore.Tests.Jam
{
    /// <summary>
    /// What a build reports about its tries for the bench (P9): the plain generator's failed tries, the coverer's checks with
    /// the ones that ran out, and the budgets that belong to the generator's version (TC16).
    /// </summary>
    public sealed class LotBuildTriesTests
    {
        private static readonly PackId Campaign = PackId.Parse("campaign-jam").Or(default);

        private static readonly NodeBudget Ample = new(20_000_000);

        [Fact]
        public void A_generated_level_names_why_each_try_before_it_failed()
        {
            int withFailures = 0;
            for (int slot = 0; slot < 100; slot++)
            {
                var index = new LevelIndex(slot);
                if (LotGenerator.Generate(Campaign, index, Plans.Golden.For(index).Plain) is GenerateResult.Generated generated)
                {
                    Assert.Equal(generated.Lot.Tries - 1, generated.Lot.FailedTries.Count);
                    withFailures += generated.Lot.FailedTries.IsEmpty ? 0 : 1;
                }
            }

            Assert.True(withFailures > 0, "No generated level had a failed try before it.");
        }

        [Fact]
        public void A_build_carries_the_plain_tries_and_the_coverers_checks()
        {
            // Slot 62 is rejected by the plain generator; slot 24 is the first covered slot, slot 0 a plain one.
            var rejected = Assert.IsType<BuildResult.Rejected>(LotPackBuilder.Build(Campaign, new LevelIndex(62), Plans.Golden));
            var covered = Assert.IsType<BuildResult.Built>(LotPackBuilder.Build(Campaign, new LevelIndex(24), Plans.Golden));
            var plain = Assert.IsType<BuildResult.Built>(LotPackBuilder.Build(Campaign, new LevelIndex(0), Plans.Golden));
            var generated = Assert.IsType<GenerateResult.Generated>(LotGenerator.Generate(Campaign, new LevelIndex(24), Plans.Golden.For(new LevelIndex(24)).Plain));

            Assert.Equal(BuildFailure.PlainRejected, rejected.Reason);
            Assert.Equal(rejected.GeneratorTries, rejected.FailedPlainTries);
            Assert.Equal(LotGenerator.TriesPerSlot, rejected.FailedPlainTries.Count);
            Assert.Equal(generated.Lot.FailedTries, covered.FailedPlainTries);
            Assert.True(covered.ClueChecks.Checks > 0, "The covered slot ran no clue check.");
            Assert.Equal(0, covered.ClueChecks.Overruns);
            Assert.Equal(ClueChecks.None, plain.ClueChecks);
        }

        [Fact]
        public void A_slot_the_coverer_rejects_still_carries_the_checks_its_tries_ran()
        {
            // cover-hunt-111160's slot 44 is a D2 slot whose coverer gives up after its 20 tries (LotGradingTests).
            var rejected = Assert.IsType<BuildResult.Rejected>(LotPackBuilder.Build(PackId.Parse("cover-hunt-111160").Or(default), new LevelIndex(44), Plans.Golden));

            Assert.Equal(BuildFailure.CoverRejected, rejected.Reason);
            Assert.True(rejected.ClueChecks.Checks >= LotCoverer.TriesPerSlot, "Fewer checks than the coverer's tries: " + rejected.ClueChecks);
            Assert.Equal(0, rejected.ClueChecks.Overruns);
        }

        [Fact]
        public void The_generators_budgets_belong_to_the_golden_plan_s_generator_version_1()
        {
            // TC16: a budget that changes generated levels gives every content plan a new generatorVersion, and a pin it
            // moves is re-pinned only with the user's approval. The golden plan's version is the pins' version: change these
            // together, or not at all. The campaign's plan takes a new version at each tuning as well (Q29), so it is not
            // pinned here.
            Assert.Equal((1, 200_000, 200_000), (Plans.Golden.GeneratorVersion.Value, LotBudgets.PeakPar.Nodes, LotBudgets.Clues.Nodes));
        }

        [Fact]
        public void The_coverers_checks_add_up_over_its_tries()
        {
            var built = Assert.IsType<BuildResult.Built>(LotPackBuilder.Build(Campaign, new LevelIndex(29), Plans.Golden));
            var cover = Assert.IsType<CoverResult.Covered>(LotCoverer.Cover(
                Assert.IsType<GenerateResult.Generated>(LotGenerator.Generate(Campaign, new LevelIndex(29), Plans.Golden.For(new LevelIndex(29)).Plain)).Lot.Level,
                Campaign, new LevelIndex(29), Assert.IsType<CoverPlan>(Plans.Golden.For(new LevelIndex(29)).Covers.Or(default!))));

            Assert.Equal(cover.Checks, built.ClueChecks);
            Assert.True(
                cover.Checks.Checks >= cover.Lot.Tries + 2,
                "Every try grades its bare covers (a level without tags always loads), and the try that covers the level grades it again and checks its uniqueness.");
            Assert.True(new[] { built }.All(result => result.ClueChecks.Overruns == 0));
        }

        [Fact]
        public void A_grade_or_a_uniqueness_check_that_runs_out_counts_as_a_check_and_as_an_overrun()
        {
            // A D3 slot's grade and uniqueness answer with an ample budget and run out of a one-node one.
            LotClues clues = new[] { 64, 69, 74, 79 }
                .Select(slot => new LotClues(Assert.IsType<BuildResult.Built>(LotPackBuilder.Build(Campaign, new LevelIndex(slot), Plans.Golden)).Level.Level))
                .First(candidate => candidate.GradeMeasured(Ample).Nodes.Value > 1);
            DeductionGrade graded = clues.Grade(Ample);
            DeductionGrade gradeRanOut = clues.Grade(new NodeBudget(1));
            Uniqueness unique = UniquenessCheck.Run(clues, Ample);
            Uniqueness uniquenessRanOut = UniquenessCheck.Run(clues, new NodeBudget(1));

            Assert.IsType<DeductionGrade.Graded>(graded);
            Assert.IsType<DeductionGrade.BudgetExceeded>(gradeRanOut);
            Assert.IsType<Uniqueness.Unique>(unique);
            Assert.IsType<Uniqueness.BudgetExceeded>(uniquenessRanOut);
            Assert.Equal(new ClueChecks(1, 0), ClueChecks.None.Plus(graded));
            Assert.Equal(new ClueChecks(1, 1), ClueChecks.None.Plus(gradeRanOut));
            Assert.Equal(new ClueChecks(1, 0), ClueChecks.None.Plus(unique));
            Assert.Equal(new ClueChecks(1, 1), ClueChecks.None.Plus(uniquenessRanOut));
            Assert.Equal(new ClueChecks(4, 2), ClueChecks.None.Plus(graded).Plus(gradeRanOut).Plus(unique).Plus(uniquenessRanOut));
        }
    }
}
