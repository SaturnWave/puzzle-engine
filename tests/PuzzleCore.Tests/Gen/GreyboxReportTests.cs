using System;
using System.Linq;
using PuzzleCore.Gen;
using PuzzleCore.Jam;
using PuzzleCore.Packs;
using PuzzleCore.Randomness;
using PuzzleCore.Tests.Support;
using Xunit;
using static PuzzleCore.Tests.Support.GreyboxSamples;

namespace PuzzleCore.Tests.Gen
{
    /// <summary>The greybox build's report (P12, Q88): each couple's kept pair with its remaining gaps, and every slot of every couple.</summary>
    public sealed class GreyboxReportTests
    {
        [Fact]
        public void The_couples_report_lists_each_kept_pair_with_its_twin_figures_and_gaps()
        {
            Assert.Equal(
                "couple,first_slot,second_slot,first_twin_greedy,second_twin_greedy,twin_greedy_gap,first_twin_planner3,second_twin_planner3,twin_planner3_gap\n"
                + "0,11,13,500,540,40,800,830,30\n"
                + "1,14,16,300,320,20,700,650,50\n",
                GreyboxReport.WriteCouples(Build()));
        }

        [Fact]
        public void The_candidates_report_lists_every_slot_of_every_couple_in_slot_order()
        {
            Assert.Equal(
                "couple,slot,result,twin_greedy,twin_planner3,kept\n"
                + "0,11,Built,500,800,first\n"
                + "0,12,Built,505,900,\n"
                + "0,13,Built,540,830,second\n"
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
            Enumerable.Repeat(Plain, 11),
            new[]
            {
                new GreyboxCouple(new[] { Candidate(11, 500, 800), Candidate(12, 505, 900), Candidate(13, 540, 830) }, Array.Empty<RejectedSlot>()),
                new GreyboxCouple(
                    new[] { Candidate(14, 300, 700), Candidate(16, 320, 650) },
                    new[] { new RejectedSlot(new LevelIndex(15), new BuildResult.Rejected(BuildFailure.CoverRejected)) }),
            });
    }
}
