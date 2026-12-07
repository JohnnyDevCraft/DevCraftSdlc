namespace DevCraft.Core.FeatureReads;

/// <summary>The budget a bounded response was built to: its size limit and unit.</summary>
public sealed record BudgetInfo(int Limit, string Unit)
{
    public static BudgetInfo Current { get; } = new(ResponseBudget.MaxToolTextBytes, ResponseBudget.Unit);
}
