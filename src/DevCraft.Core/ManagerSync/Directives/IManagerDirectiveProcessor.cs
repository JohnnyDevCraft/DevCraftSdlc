namespace DevCraft.Core.ManagerSync.Directives;

/// <summary>
/// The directive step of one sync cycle (WI-128 Phase 10, R26 to R33a). <c>ManagerSyncCycle</c> calls
/// <see cref="ProcessAsync"/> only after that cycle's heartbeat succeeded (A9), and <see cref="FlushEventsAsync"/> after
/// the push. Implementations never throw for a single bad directive; they report it to Manager and continue.
/// </summary>
public interface IManagerDirectiveProcessor
{
    /// <summary>Pulls pending directives, runs each authorized one exactly once and reports its result.</summary>
    Task ProcessAsync(ManagerDirectiveCycleContext context, CancellationToken cancellationToken);

    /// <summary>Re-sends undelivered directive events recorded under the current origin only (A8).</summary>
    Task FlushEventsAsync(ManagerDirectiveCycleContext context, CancellationToken cancellationToken);
}
