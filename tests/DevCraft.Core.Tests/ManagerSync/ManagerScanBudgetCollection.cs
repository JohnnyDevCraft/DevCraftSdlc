namespace DevCraft.Core.Tests.ManagerSync;

/// <summary>Runs the scan budget test with no other test class in parallel (TEST-093).</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class ManagerScanBudgetCollection
{
    public const string Name = "Manager scan budget";
}
