namespace PuzzleCore.Jam
{
    /// <summary>
    /// A search's answer with the nodes it visited. The bench (P9) reads the nodes to set and check the default budgets
    /// (<see cref="LotBudgets"/>); every other caller takes only the answer.
    /// </summary>
    public sealed record Measured<TResult>(TResult Result, NodeCount Nodes);
}
