namespace DevCraft.Core.ManagerSync;

/// <summary>One sync cycle (TASK-103); the background loop calls it, never two at a time.</summary>
public interface IManagerSyncCycle
{
    /// <summary>Runs one cycle. <paramref name="reconcile"/> asks for a Reconciliation session (only with <c>safe-full-sync</c>, R25).</summary>
    Task<ManagerSyncCycleResult> RunAsync(bool reconcile, CancellationToken cancellationToken);
}
