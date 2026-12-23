using System;
using System.Collections.Generic;
using System.Linq;
using PuzzleCore.Bot.Jam;
using PuzzleCore.Jam;
using PuzzleCore.Packs;
using PuzzleCore.Randomness;

namespace PuzzleCore.Gen
{
    /// <summary>The greybox test's two forms (Q88): A shows each couple's first board covered and its second plain, B the reverse.</summary>
    public enum GreyboxForm
    {
        A,
        B,
    }

    /// <summary>
    /// A couple (from 0, in plan order) whose slots built other than <see cref="GreyboxPlan.CandidatesPerCouple"/>
    /// candidates, with its slots and how many it built. Build it with named arguments: the couple and the count are both
    /// numbers.
    /// </summary>
    public sealed record CoupleMisfit(int Couple, SlotRun Slots, int CandidatesBuilt);

    /// <summary>The greybox build, or why it makes no forms. Closed set.</summary>
    public abstract record GreyboxResult
    {
        private GreyboxResult()
        {
        }

        public sealed record Built(GreyboxBuild Build) : GreyboxResult;

        /// <summary>
        /// The plan does not fit this build, so it makes no forms: the build left out a warm-up slot, or a couple's slots
        /// built other than <see cref="GreyboxPlan.CandidatesPerCouple"/> candidates. Every such slot and couple is listed,
        /// in slot order. The plan needs another entry or other slot counts there; as a couple's slots move only the slots
        /// after it, the first couple named is the one to change before building again.
        /// </summary>
        public sealed record Misfit(ReadOnlyArray<RejectedSlot> WarmUpRejected, ReadOnlyArray<CoupleMisfit> MisfitCouples) : GreyboxResult;
    }

    /// <summary>
    /// The greybox test's levels as one build made them (P12, Q88): the warm-up's levels and the couples, each with its
    /// candidates and kept pair. Both forms come from it: the warm-up, then each couple's first and second board in plan
    /// order, so covered and plain levels alternate, form A covering each couple's first board and form B its second.
    /// Each tester plays one form, so never the same board twice. A form is its own pack, with the build's pack id and
    /// "-a" or "-b".
    /// </summary>
    public sealed class GreyboxBuild
    {
        public GreyboxBuild(PackId pack, GeneratorVersion generatorVersion, IEnumerable<BuiltLevel> warmUp, IEnumerable<GreyboxCouple> couples)
        {
            WarmUp = ReadOnlyArray.CopyOf(warmUp);
            Couples = ReadOnlyArray.CopyOf(couples);
            if (WarmUp.Count != GreyboxPlan.WarmUpSlots)
            {
                throw new ArgumentException("The warm-up has the greybox plan's warm-up slot count of levels.", nameof(warmUp));
            }

            if (Couples.IsEmpty)
            {
                throw new ArgumentException("A greybox build has at least one couple.", nameof(couples));
            }

            if (!HasRoomForForms(pack, Couples.Count))
            {
                throw new ArgumentException("The pack id leaves no room for the forms' pack ids and level ids.", nameof(pack));
            }

            Pack = pack;
            GeneratorVersion = generatorVersion;
        }

        /// <summary>Both forms, A first.</summary>
        public static ReadOnlyArray<GreyboxForm> Forms { get; } = ReadOnlyArray.Of(GreyboxForm.A, GreyboxForm.B);

        /// <summary>The build's pack id, which the candidates were built and measured under.</summary>
        public PackId Pack { get; }

        /// <summary>The greybox plan's generator version (Q29), which both forms' headers carry.</summary>
        public GeneratorVersion GeneratorVersion { get; }

        public ReadOnlyArray<BuiltLevel> WarmUp { get; }

        public ReadOnlyArray<GreyboxCouple> Couples { get; }

        /// <summary>A form's level count: the warm-up's and two per couple.</summary>
        public int FormLength => FormLengthOf(Couples.Count);

        /// <summary>Whether the pack id leaves room for both forms' pack ids and the level ids of their slots.</summary>
        public static bool HasRoomForForms(PackId pack, int couples) =>
            Forms.All(form => FormPackOf(pack, form).TryGet(out PackId formPack) && LotGrading.HasRoomForIds(formPack, FormLengthOf(couples)));

        /// <summary>The pack id of a build's form, the build's with "-a" or "-b"; None when that is too long for a pack id.</summary>
        public static Option<PackId> FormPackOf(PackId pack, GreyboxForm form) => form switch
        {
            GreyboxForm.A => PackId.Parse(pack.Value + "-a"),
            GreyboxForm.B => PackId.Parse(pack.Value + "-b"),
            _ => throw new ArgumentOutOfRangeException(nameof(form), form, "Unknown greybox form."),
        };

        /// <summary>The form's pack id, the build's with "-a" or "-b".</summary>
        public PackId FormPack(GreyboxForm form) => FormPackOf(Pack, form).TryGet(out PackId formPack)
            ? formPack
            : throw new InvalidOperationException("The constructor checked that the form's pack id is well formed.");

        /// <summary>
        /// The form's levels in play order: the warm-up, then each couple's first and second board, form A covering the
        /// first, form B the second.
        /// </summary>
        public IEnumerable<BuiltLevel> LevelsOf(GreyboxForm form)
        {
            bool coversFirst = form switch
            {
                GreyboxForm.A => true,
                GreyboxForm.B => false,
                _ => throw new ArgumentOutOfRangeException(nameof(form), form, "Unknown greybox form."),
            };

            return WarmUp.Concat(Couples.SelectMany(couple => new[]
            {
                coversFirst ? couple.First.Covered : couple.First.Plain,
                coversFirst ? couple.Second.Plain : couple.Second.Covered,
            }));
        }

        /// <summary>
        /// The form as a pack, each level graded in its own slot of the form's pack. DeadEnd's playouts are keyed by the pack
        /// and the slot, so a board's DeadEnd differs a little between the forms (and from the build's slot). Every call
        /// grades the form's levels again, about a tenth of a second a level for DeadEnd's 1,000 playouts.
        /// </summary>
        public GradedLotPack GradeForm(GreyboxForm form)
        {
            PackId pack = FormPack(form);
            IEnumerable<GradedLot> levels = LevelsOf(form).Select((level, slot) =>
                LotGrading.Grade(pack, new PackSlot(new LevelIndex(slot), new BuildResult.Built(level))) is LotGradeResult.Graded graded
                    ? graded.Lot
                    : throw new InvalidOperationException("A built level always grades."));
            return new GradedLotPack(pack, GeneratorVersion, levels);
        }

        /// <summary>A form's level count for this many couples: the warm-up's and two per couple.</summary>
        internal static int FormLengthOf(int couples) => checked(GreyboxPlan.WarmUpSlots + (2 * couples));
    }

    /// <summary>
    /// The greybox build (P12, Q88): the greybox plan's slots built in order as a pack's are (<see cref="LotPackSequence"/>,
    /// with the novelty gate and the plan's bot gates played by <see cref="LotGateBots"/>), each couple's candidate measured
    /// on its plain twin by Greedy and Planner3 over sim's 200 runs as soon as it is built (<see cref="LotSim.WonPerMille"/>,
    /// keyed by the build's pack and the candidate's slot), and each couple's pair kept. Every level, the warm-up's too, is
    /// built from the plan's entries under the build's pack id: new boards, not another pack's levels.
    /// </summary>
    public static class LotGreybox
    {
        /// <summary>
        /// The build of the plan under the pack id. The candidates' runs are spread over up to <paramref name="workers"/>
        /// threads; the bot gates, as every pack build plays them, use every processor. <paramref name="onSlot"/> hears each
        /// slot in order once it is built and, in a couple, measured, with its candidate when it is one. The pack id must
        /// leave room for the build's level ids and the forms' (<see cref="HasRoomForIds"/>). A bot run that breaks the
        /// engine's rules throws InvalidOperationException, as sim reports it.
        /// </summary>
        public static GreyboxResult Build(PackId pack, GreyboxPlan plan, WorkerCount workers, Action<PackSlot, Option<GreyboxCandidate>>? onSlot = null)
        {
            if (!HasRoomForIds(pack, plan))
            {
                throw new ArgumentException("The pack id leaves no room for the build's or the forms' level ids.", nameof(pack));
            }

            var sequence = new LotPackSequence(pack, plan.Content, NoveltyWindow.Empty, LotGateBots.Instance);
            var warmUp = new List<BuiltLevel>();
            var warmUpRejected = new List<RejectedSlot>();
            foreach (LevelIndex _ in GreyboxPlan.WarmUp.Slots)
            {
                PackSlot slot = sequence.BuildNext();
                switch (slot.Result)
                {
                    case BuildResult.Built built:
                        warmUp.Add(built.Level);
                        break;
                    case BuildResult.Rejected rejection:
                        warmUpRejected.Add(new RejectedSlot(slot.Slot, rejection));
                        break;
                    default:
                        throw new InvalidOperationException("BuildResult is a closed set.");
                }

                onSlot?.Invoke(slot, Option.None<GreyboxCandidate>());
            }

            var couples = new List<MeasuredCouple>();
            foreach (SlotRun slots in plan.Couples)
            {
                var couple = new MeasuredCouple(slots);
                foreach (LevelIndex _ in slots.Slots)
                {
                    PackSlot slot = sequence.BuildNext();
                    Option<GreyboxCandidate> candidate = couple.Add(pack, slot, workers);
                    onSlot?.Invoke(slot, candidate);
                }

                couples.Add(couple);
            }

            CoupleMisfit[] misfits = couples
                .Select((couple, index) => new CoupleMisfit(Couple: index, Slots: couple.Slots, CandidatesBuilt: couple.Candidates.Count))
                .Where(couple => couple.CandidatesBuilt != GreyboxPlan.CandidatesPerCouple)
                .ToArray();
            if (warmUpRejected.Count > 0 || misfits.Length > 0)
            {
                return new GreyboxResult.Misfit(ReadOnlyArray.CopyOf(warmUpRejected), ReadOnlyArray.CopyOf(misfits));
            }

            return new GreyboxResult.Built(new GreyboxBuild(
                pack,
                plan.Content.GeneratorVersion,
                warmUp,
                couples.Select(couple => new GreyboxCouple(couple.Candidates, couple.Rejected))));
        }

        /// <summary>Whether the pack id leaves room for the level ids of the build's slots and of both forms' slots.</summary>
        public static bool HasRoomForIds(PackId pack, GreyboxPlan plan) =>
            LotGrading.HasRoomForIds(pack, plan.Length) && GreyboxBuild.HasRoomForForms(pack, plan.Couples.Count);

        /// <summary>A couple's slots as the build goes through them: the candidates so far and the slots it left out.</summary>
        private sealed class MeasuredCouple
        {
            public MeasuredCouple(SlotRun slots)
            {
                Slots = slots;
            }

            public SlotRun Slots { get; }

            public List<GreyboxCandidate> Candidates { get; } = new();

            public List<RejectedSlot> Rejected { get; } = new();

            /// <summary>The slot's level as a candidate, measured on its plain twin; None when the build left the slot out.</summary>
            public Option<GreyboxCandidate> Add(PackId pack, PackSlot slot, WorkerCount workers)
            {
                switch (slot.Result)
                {
                    case BuildResult.Built built:
                        if (!built.Plain.TryGet(out BuiltLevel? plain))
                        {
                            throw new InvalidOperationException("A couple's slots are covered, so each build keeps its plain level.");
                        }

                        var candidate = new GreyboxCandidate(
                            slot: slot.Slot,
                            covered: built.Level,
                            plain: plain,
                            twinGreedy: LotSim.WonPerMille(pack, slot.Slot, plain, LotBots.Greedy, workers),
                            twinPlanner3: LotSim.WonPerMille(pack, slot.Slot, plain, LotBots.Planner3, workers));
                        Candidates.Add(candidate);
                        return Option.Some(candidate);
                    case BuildResult.Rejected rejection:
                        Rejected.Add(new RejectedSlot(slot.Slot, rejection));
                        return Option.None<GreyboxCandidate>();
                    default:
                        throw new InvalidOperationException("BuildResult is a closed set.");
                }
            }
        }
    }
}
