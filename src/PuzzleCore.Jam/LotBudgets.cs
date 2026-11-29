namespace PuzzleCore.Jam
{
    /// <summary>
    /// Covered Lot's default node budgets, set from the bench's measurements at the content caps (P9, TC16; `bench`). Budgets
    /// count nodes, never time, so every machine gets the same answers. The generator's budgets shape the levels it makes:
    /// changing one changes generated content and gives every content plan a new generator version
    /// (<see cref="LotContentPlan.GeneratorVersion"/>, Q29).
    /// </summary>
    public static class LotBudgets
    {
        /// <summary>The generator's PeakPar solve, for each bay count it tries.</summary>
        public static NodeBudget PeakPar { get; } = new(200_000);

        /// <summary>The coverer's grade and uniqueness checks of a covered level.</summary>
        public static NodeBudget Clues { get; } = new(200_000);

        /// <summary>
        /// The fail screen's near-miss solve. With the rewind-reach solve it answers within 250 ms on the mid-range reference
        /// phone (Q45): on a phone assumed 10 times slower than the PC, at the bench's highest cost per node, two solves that
        /// both run out still answer within that aim, while the bench's p99 is a few dozen nodes. An overrun is Unknown, which
        /// the fail offer never sells.
        /// </summary>
        public static NodeBudget NearMiss { get; } = new(10_000);

        /// <summary>The fail screen's rewind-reach solve; see <see cref="NearMiss"/>.</summary>
        public static NodeBudget RewindReach { get; } = new(10_000);

        /// <summary>
        /// The fail cause's solve of each entry it checks. The cause is worked out on the phone (TC9, decided in P9 from its
        /// measured cost), after the fail screen has answered, and logged with the fail.
        /// </summary>
        public static NodeBudget FailCausePerEntry { get; } = new(10_000);
    }
}
