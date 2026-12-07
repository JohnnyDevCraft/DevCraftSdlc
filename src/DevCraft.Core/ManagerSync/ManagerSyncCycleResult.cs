namespace DevCraft.Core.ManagerSync;

/// <summary>The outcome of one sync cycle and, when it did not succeed, the plain (redacted) reason.</summary>
public sealed record ManagerSyncCycleResult(ManagerSyncCycleOutcome Outcome, string? Message)
{
    public static ManagerSyncCycleResult Succeeded() => new(ManagerSyncCycleOutcome.Succeeded, null);

    public static ManagerSyncCycleResult Failed(string message) => new(ManagerSyncCycleOutcome.Failed, message);

    public static ManagerSyncCycleResult Stopped(string message) => new(ManagerSyncCycleOutcome.Stopped, message);
}
