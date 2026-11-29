namespace PuzzleCore.Jam
{
    /// <summary>
    /// Covered Lot's default node budgets (P9, TC16). Budgets count nodes, never time, so every machine gets the same answers.
    /// The generator's budgets are the ones it had before P9; the bench confirmed them at the content caps, where none of
    /// its tries ran out. They shape the levels it makes: changing one changes generated content and gives every content
    /// plan a new generator version (<see cref="LotContentPlan.GeneratorVersion"/>, Q29). The fail screen's budgets are
    /// P9's, set from the bench.
    /// </summary>
    public static class LotBudgets
    {
        /// <summary>The generator's PeakPar solve, for each bay count it tries.</summary>
        public static NodeBudget PeakPar { get; } = new(200_000);

        /// <summary>The coverer's grade and uniqueness checks of a covered level.</summary>
        public static NodeBudget Clues { get; } = new(200_000);

        /// <summary>
        /// The fail screen's near-miss solve. With the rewind-reach solve it answers within 250 ms on the mid-range reference
        /// phone (Q45): at the content caps the bench timed a fail screen whose two solves both run out at about 10 ms on the PC
        /// in a release build, about 100 ms on a phone assumed 10 times slower, while the bench's p99 solve is a few dozen
        /// nodes. An overrun is Unknown, which the fail offer never sells.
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
