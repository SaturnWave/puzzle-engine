using System;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using PuzzleCore.Gen;
using PuzzleCore.Packs;
using PuzzleCore.Search;
using PuzzleCore.Tests.Support;
using Xunit;

namespace PuzzleCore.Tests.Gen
{
    /// <summary>
    /// The committed greybox build (P12 item 2, Q88): both forms' pack and presentation files and the build's report are
    /// what the committed plan builds now, the forms match their pins, every couple chose from three candidates, and each
    /// committed form opens with the same warm-up and then holds each couple's two boards, one covered and one plain, the
    /// other way round in the other form. A changed pin means a pack testers play would change: stop and ask the user
    /// before re-pinning, and give a changed pack a new pack id (Q88) and its plan a new generator version (Q29).
    /// </summary>
    public sealed class CommittedGreyboxTests
    {
        private const string FormAPackPin = "c7c9eee46646bfe283b97eb0e71e1511ce6f74d8e05aaff641ed27a8709dc852";
        private const string FormAPresentationPin = "c10ff4c2a66a5bb9961756774676620afcac2a13381b9dc9bb7d64048cdb006e";
        private const string FormBPackPin = "e17a8af301993e833df30f7eef5fda866e7a116f7939ce42712c1fe35e30430c";
        private const string FormBPresentationPin = "ec24827677eabfc643b784891c92313f7696bdd8c335babe4f8587a00a309601";

        [Fact]
        public void The_committed_forms_and_report_are_what_the_greybox_plan_builds_now()
        {
            // A change that alters the build, with packs/jam/greybox left as it was, fails here. Rebuild packs/jam/greybox
            // with "greybox <new packId> <outDir> --plan packs/jam/greybox/greybox-jam.plan.json" after asking (see above).
            foreach (GreyboxForm form in GreyboxBuild.Forms)
            {
                GradedLotPack built = CommittedGreybox.GradedForm(form);
                Assert.True(
                    CommittedGreybox.Text(LotPackFiles.PackFileName(built.Pack)) == PackJson.Write(LotPackWriter.ContainerOf(built)),
                    "form " + form.ToString() + "'s pack is not what the plan builds now");
                Assert.True(
                    CommittedGreybox.Text(LotPackFiles.PresentationFileName(built.Pack)) == PresentationJson.Write(built.Presentation),
                    "form " + form.ToString() + "'s presentation file is not what the plan builds now");
            }

            Assert.Equal(CommittedGreybox.Text(GreyboxReport.CouplesFileName(CommittedGreybox.Pack)), GreyboxReport.WriteCouples(CommittedGreybox.Build));
            Assert.Equal(CommittedGreybox.Text(GreyboxReport.CandidatesFileName(CommittedGreybox.Pack)), GreyboxReport.WriteCandidates(CommittedGreybox.Build));
        }

        [Fact]
        public void Both_forms_match_their_pins()
        {
            AssertPinned(PackJson.Write(LotPackWriter.ContainerOf(CommittedGreybox.GradedForm(GreyboxForm.A))), FormAPackPin, "form A's pack");
            AssertPinned(PresentationJson.Write(CommittedGreybox.GradedForm(GreyboxForm.A).Presentation), FormAPresentationPin, "form A's presentation file");
            AssertPinned(PackJson.Write(LotPackWriter.ContainerOf(CommittedGreybox.GradedForm(GreyboxForm.B))), FormBPackPin, "form B's pack");
            AssertPinned(PresentationJson.Write(CommittedGreybox.GradedForm(GreyboxForm.B).Presentation), FormBPresentationPin, "form B's presentation file");
        }

        [Fact]
        public void Every_couple_chose_its_pair_from_three_candidates()
        {
            Assert.Equal(40, CommittedGreybox.Build.Couples.Count);
            Assert.All(CommittedGreybox.Build.Couples, couple => Assert.Equal(3, couple.Candidates.Count));
        }

        [Fact]
        public void Each_committed_form_opens_with_the_same_warm_up_then_shows_each_board_once_covered_in_one_form()
        {
            PackFile formA = CommittedGreybox.Container(GreyboxForm.A);
            PackFile formB = CommittedGreybox.Container(GreyboxForm.B);
            PresentationFile gradesA = CommittedGreybox.Presentation(GreyboxForm.A);
            PresentationFile gradesB = CommittedGreybox.Presentation(GreyboxForm.B);

            Assert.Equal(91, formA.Levels.Count);
            Assert.Equal(91, formB.Levels.Count);
            Assert.Equal(formA.Levels.Take(11).Select(level => level.Text), formB.Levels.Take(11).Select(level => level.Text));
            for (int slot = 11; slot < 91; slot++)
            {
                bool coveredInA = slot % 2 == 1;
                (PackLevel covered, PackLevel plain) = coveredInA ? (formA.Levels[slot], formB.Levels[slot]) : (formB.Levels[slot], formA.Levels[slot]);
                Assert.Equal(coveredInA ? LevelKind.Think : LevelKind.Plan, gradesA.Levels[slot].Grade.Kind);
                Assert.Equal(coveredInA ? LevelKind.Plan : LevelKind.Think, gradesB.Levels[slot].Grade.Kind);
                Assert.Equal(WithoutCovers(covered.Text), plain.Text);
                Assert.NotEqual(covered.Text, plain.Text);
            }

            Assert.Equal(91, formA.Levels.Concat(formB.Levels).Select(level => WithoutCovers(level.Text)).Distinct(StringComparer.Ordinal).Count());
        }

        private static void AssertPinned(string text, string pin, string what)
        {
            string actual = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
            Assert.True(actual == pin, what + " changed (now " + actual + "): a pack testers play would change. Ask before re-pinning.");
        }

        /// <summary>The level's text with its covers and tags lines emptied.</summary>
        private static string WithoutCovers(string text) => string.Join("\n", text.Split('\n').Select(line =>
            line.StartsWith("covers=", StringComparison.Ordinal) ? "covers="
            : line.StartsWith("clues=", StringComparison.Ordinal) ? "clues="
            : line));
    }
}
