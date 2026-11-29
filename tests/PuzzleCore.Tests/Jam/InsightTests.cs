using System.Collections.Generic;
using PuzzleCore.Jam;
using PuzzleCore.Play;
using PuzzleCore.Records;
using PuzzleCore.Rules;
using Xunit;
using static PuzzleCore.Tests.Jam.Boards;

namespace PuzzleCore.Tests.Jam
{
    /// <summary>
    /// Insight's refusals (Q27, P6): Covered Lot lets its one Insight show a covered vehicle still in the lot and not yet
    /// seen, only while the attempt is in play, and a refused Insight is not spent. Rules without IInsightRules keep only
    /// the limit.
    /// </summary>
    public sealed class InsightTests
    {
        private static readonly StepResult<ExitRejection> Unavailable = new StepResult<ExitRejection>.Refused(InvalidReason.InsightUnavailable);

        [Theory]
        [InlineData(0)] // open, in the lot
        [InlineData(9)] // no such vehicle on this board of nine
        [InlineData(23)] // the highest PieceId
        [InlineData(40)] // beyond the PieceIds
        [InlineData(200)] // beyond the SeenSet's 64 cells
        public void An_insight_on_anything_but_a_covered_vehicle_is_refused_and_not_spent(int cell)
        {
            // The brief's 6×6 board: pieces 3 and 7 are covered.
            Attempt<LotState, Exit, ExitRejection> attempt = Begin(Load(SixBySix()));

            Assert.Equal(Unavailable, attempt.UseInsight(Cell(cell)));
            Assert.False(attempt.InsightUsed);
            Assert.Equal(default(SeenSet), attempt.Seen);
            Assert.IsType<StepResult<ExitRejection>.Done>(attempt.UseInsight(Cell(3)));
        }

        [Fact]
        public void An_insight_on_a_covered_vehicle_that_has_left_is_refused()
        {
            Attempt<LotState, Exit, ExitRejection> attempt = Begin(Load(SixBySix()));
            Play(attempt, 0, 3); // piece 3 leaves and lifts its cover

            Assert.Equal(Unavailable, attempt.UseInsight(Cell(3)));
            Assert.IsType<StepResult<ExitRejection>.Done>(attempt.UseInsight(Cell(7)));
        }

        [Fact]
        public void An_insight_on_a_fail_screen_is_refused_and_works_once_play_resumes()
        {
            // Four free cars fill the four bays; piece 8 is still covered in the lot.
            Attempt<LotState, Exit, ExitRejection> attempt = Begin(FreeCarsWithCoversOn(8));
            Play(attempt, 0, 1, 2, 4);
            Assert.IsType<Outcome.Failed>(attempt.Outcome);

            Assert.Equal(Unavailable, attempt.UseInsight(Cell(8)));
            Assert.False(attempt.InsightUsed);

            Assert.IsType<StepResult<ExitRejection>.Done>(attempt.TakeSpare());
            Assert.IsType<StepResult<ExitRejection>.Done>(attempt.UseInsight(Cell(8)));
        }

        [Fact]
        public void A_seen_cover_that_a_rewind_brings_back_is_refused()
        {
            // Unfenced, a rewind puts the lifted cover's vehicle back in the lot, but its colour is already seen.
            LotLevel level = FreeCarsWithCoversOn(0, 8);
            Attempt<LotState, Exit, ExitRejection> attempt = Begin(new UnfencedJamRules(level), level);
            Play(attempt, 0, 1, 2, 4);
            Assert.IsType<StepResult<ExitRejection>.Done>(attempt.Rewind(new MoveCount(4)));
            Assert.True(new JamRules(level).IsHidden(attempt.Current, Cell(0)));

            Assert.Equal(Unavailable, attempt.UseInsight(Cell(0)));
            Assert.IsType<StepResult<ExitRejection>.Done>(attempt.UseInsight(Cell(8)));
        }

        [Fact]
        public void The_mode_is_checked_before_the_cell()
        {
            LotLevel level = FreeCarsWithCoversOn(8);
            var attempt = new Attempt<LotState, Exit, ExitRejection>(new JamRules(level), LotState.Start(level), PlayMode.DailyProof);

            Assert.Equal(new StepResult<ExitRejection>.Refused(InvalidReason.BoosterInCompetitiveMode), attempt.UseInsight(Cell(1)));
        }

        [Fact]
        public void The_end_of_the_attempt_is_checked_before_the_cell()
        {
            Attempt<LotState, Exit, ExitRejection> attempt = Begin(FreeCarsWithCoversOn(8));
            Assert.IsType<StepResult<ExitRejection>.Done>(attempt.Concede());

            Assert.Equal(new StepResult<ExitRejection>.Refused(InvalidReason.ActionAfterEnd), attempt.UseInsight(Cell(1)));
        }

        [Fact]
        public void The_limit_is_checked_before_the_cell()
        {
            Attempt<LotState, Exit, ExitRejection> attempt = Begin(FreeCarsWithCoversOn(8));
            Assert.IsType<StepResult<ExitRejection>.Done>(attempt.UseInsight(Cell(8)));

            Assert.Equal(new StepResult<ExitRejection>.Refused(InvalidReason.InsightLimit), attempt.UseInsight(Cell(1)));
        }

        [Fact]
        public void A_record_with_an_unavailable_insight_is_invalid_at_it()
        {
            var rules = new JamRules(Load(SixBySix()));

            ReplayReport report = Replay.Run(rules, rules.Start, PlayMode.Campaign, ReadOnlyArray.Of<RecordAction<Exit>>(
                new RecordAction<Exit>.Move(new Exit(new PieceId(0)), new ElapsedMs(0)),
                new RecordAction<Exit>.UseInsight(Cell(1), new ElapsedMs(0))));

            Assert.Equal(new ReplayVerdict.Invalid(new ActionIndex(1), InvalidReason.InsightUnavailable), report.Verdict);
        }

        [Fact]
        public void Rules_without_insight_rules_allow_any_cell_at_any_point()
        {
            LotLevel level = FreeCarsWithCoversOn(8);
            Attempt<LotState, Exit, ExitRejection> attempt = Begin(new JamRulesWithoutInsightRules(level), level);
            Play(attempt, 0, 1, 2, 4);
            Assert.IsType<Outcome.Failed>(attempt.Outcome);

            Assert.IsType<StepResult<ExitRejection>.Done>(attempt.UseInsight(Cell(1))); // open, gone, on a fail screen
        }

        [Fact]
        public void Under_any_time_an_insight_works_on_a_fail_screen_but_only_on_a_hidden_cell()
        {
            LotLevel level = FreeCarsWithCoversOn(8);
            Attempt<LotState, Exit, ExitRejection> attempt = Begin(new AnyTimeInsightJamRules(level), level);
            Play(attempt, 0, 1, 2, 4);

            Assert.Equal(Unavailable, attempt.UseInsight(Cell(1)));
            Assert.IsType<StepResult<ExitRejection>.Done>(attempt.UseInsight(Cell(8)));
        }

        [Fact]
        public void The_cell_is_judged_in_the_current_state()
        {
            // Under these rules the first move hides nothing more, without lifting a cover: the attempt must ask the state now.
            LotLevel level = FreeCarsWithCoversOn(8);
            Attempt<LotState, Exit, ExitRejection> attempt = Begin(new HiddenUntilTheFirstMoveRules(level), level);
            Play(attempt, 0);

            Assert.Equal(Unavailable, attempt.UseInsight(Cell(8)));
        }

        [Fact]
        public void Covered_lot_allows_insight_only_in_play()
        {
            Assert.Equal(InsightTiming.InPlayOnly, new JamRules(Load(SixBySix())).InsightTiming);
        }

        [Fact]
        public void A_hidden_cell_is_a_covered_vehicle_still_in_the_lot()
        {
            var rules = new JamRules(Load(SixBySix()));
            LotState start = rules.Start;
            LotState later = Assert.IsType<MoveResult<LotState, ExitRejection>.Applied>(rules.TryApply(start, new Exit(new PieceId(0)))).Next;
            later = Assert.IsType<MoveResult<LotState, ExitRejection>.Applied>(rules.TryApply(later, new Exit(new PieceId(3)))).Next;

            Assert.True(rules.IsHidden(start, Cell(3)));
            Assert.True(rules.IsHidden(start, Cell(7)));
            Assert.False(rules.IsHidden(start, Cell(0)));
            Assert.False(rules.IsHidden(start, Cell(9)));
            Assert.False(rules.IsHidden(later, Cell(3)));
            Assert.True(rules.IsHidden(later, Cell(7)));
        }

        private static HiddenCell Cell(int value) => new((byte)value);

        private static Attempt<LotState, Exit, ExitRejection> Begin(LotLevel level) => Begin(new JamRules(level), level);

        private static Attempt<LotState, Exit, ExitRejection> Begin(IPuzzleRules<LotState, Exit, ExitRejection> rules, LotLevel level) =>
            new(rules, LotState.Start(level), PlayMode.Campaign);

        private static void Play(Attempt<LotState, Exit, ExitRejection> attempt, params int[] pieces)
        {
            foreach (int piece in pieces)
            {
                Assert.IsType<StepResult<ExitRejection>.Done>(attempt.Move(new Exit(new PieceId((byte)piece))));
            }
        }

        /// <summary>The Jam rules as a game whose rules do not name their hidden cells: no IInsightRules.</summary>
        private class JamRulesWithoutInsightRules : IPuzzleRules<LotState, Exit, ExitRejection>
        {
            protected JamRules Jam { get; }

            public JamRulesWithoutInsightRules(LotLevel level) => Jam = new JamRules(level);

            public RewindFence RewindFence => Jam.RewindFence;

            public void AppendLegalMoves(in LotState state, List<Exit> into) => Jam.AppendLegalMoves(state, into);

            public MoveResult<LotState, ExitRejection> TryApply(in LotState state, Exit move) => Jam.TryApply(state, move);

            public Outcome Evaluate(in LotState state) => Jam.Evaluate(state);

            public Option<LotState> TryWithOneSpare(in LotState state) => Jam.TryWithOneSpare(state);

            public CapacityCount CapacityOf(in LotState state) => Jam.CapacityOf(state);
        }

        /// <summary>The Jam rules with Insight allowed at any time, as another game could choose.</summary>
        private sealed class AnyTimeInsightJamRules : JamRulesWithoutInsightRules, IInsightRules<LotState>
        {
            public AnyTimeInsightJamRules(LotLevel level)
                : base(level)
            {
            }

            public InsightTiming InsightTiming => InsightTiming.AnyTime;

            public bool IsHidden(in LotState state, HiddenCell cell) => Jam.IsHidden(state, cell);
        }

        /// <summary>The Jam rules, except that once any vehicle has left no cell counts as hidden.</summary>
        private sealed class HiddenUntilTheFirstMoveRules : JamRulesWithoutInsightRules, IInsightRules<LotState>
        {
            public HiddenUntilTheFirstMoveRules(LotLevel level)
                : base(level)
            {
            }

            public InsightTiming InsightTiming => InsightTiming.InPlayOnly;

            public bool IsHidden(in LotState state, HiddenCell cell) => state.ExitedCount == 0 && Jam.IsHidden(state, cell);
        }
    }
}
