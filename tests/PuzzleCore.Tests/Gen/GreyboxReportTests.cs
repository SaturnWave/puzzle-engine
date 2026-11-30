using System;
using System.Linq;
using PuzzleCore.Gen;
using PuzzleCore.Jam;
using PuzzleCore.Packs;
using PuzzleCore.Randomness;
using PuzzleCore.Tests.Support;
using Xunit;

namespace PuzzleCore.Tests.Gen
{
    /// <summary>The greybox build's report (P12, Q88): each couple's kept pair with its remaining gaps, and every slot of every couple.</summary>
    public sealed class GreyboxReportTests
    {
        private static readonly Lazy<BuiltLevel> AnyLevel = new(() =>
            Assert.IsType<BuildResult.Built>(LotPackBuilder.Build(PackId.Parse("golden-gen").Or(default), new LevelIndex(0), Plans.Golden)).Level);

        [Fact]
        public void The_couples_report_lists_each_kept_pair_with_its_figures_and_gaps()
        {
            Assert.Equal(
                "couple,first_slot,second_slot,greedy_first,greedy_second,greedy_gap,planner3_first,planner3_second,planner3_gap\n"
                + "0,11,13,500,560,60,800,810,10\n"
                + "1,14,16,300,320,20,700,650,50\n",
                GreyboxReport.WriteCouples(Build()));
        }

        [Fact]
        public void The_candidates_report_lists_every_slot_of_every_couple_in_slot_order()
        {
            Assert.Equal(
                "couple,slot,result,greedy,planner3,kept\n"
                + "0,11,Built,500,800,first\n"
                + "0,12,Built,520,900,\n"
                + "0,13,Built,560,810,second\n"
                + "1,14,Built,300,700,first\n"
                + "1,15,CoverRejected,,,\n"
                + "1,16,Built,320,650,second\n",
                GreyboxReport.WriteCandidates(Build()));
        }

        [Fact]
        public void The_reports_are_named_after_the_build_s_pack()
        {
            PackId pack = PackId.Parse("greybox-jam-1").Or(default);

            Assert.Equal("greybox-jam-1.couples.csv", GreyboxReport.CouplesFileName(pack));
            Assert.Equal("greybox-jam-1.candidates.csv", GreyboxReport.CandidatesFileName(pack));
        }

        /// <summary>A build of two couples: the first keeps 11 and 13 of three, the second both of its two around a rejected slot.</summary>
        private static GreyboxBuild Build() => new(
            PackId.Parse("greybox-report").Or(default),
            new GeneratorVersion(4),
            Enumerable.Repeat(AnyLevel.Value, 11),
            new[]
            {
                new GreyboxCouple(new[] { Candidate(11, 500, 800), Candidate(12, 520, 900), Candidate(13, 560, 810) }, Array.Empty<RejectedSlot>()),
                new GreyboxCouple(
                    new[] { Candidate(14, 300, 700), Candidate(16, 320, 650) },
                    new[] { new RejectedSlot(new LevelIndex(15), new BuildResult.Rejected(BuildFailure.CoverRejected)) }),
            });

        private static GreyboxCandidate Candidate(int slot, int greedy, int planner3) =>
            new(new LevelIndex(slot), AnyLevel.Value, AnyLevel.Value, new PerMille(greedy), new PerMille(planner3));
    }
}
