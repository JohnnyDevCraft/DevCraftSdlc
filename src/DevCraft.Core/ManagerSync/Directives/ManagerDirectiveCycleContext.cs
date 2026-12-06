using DevCraft.Core.ManagerSync.Api;

namespace DevCraft.Core.ManagerSync.Directives;

/// <summary>
/// What the sync cycle hands the directive step: a factory for a fresh authenticated call context (the access token may
/// be refreshed between calls), the Manager origin the journal entries are stamped with, the server clock offset measured
/// from this cycle's heartbeat (<c>server_time - local UTC now</c>, A9) and Manager's <c>remote_directives_enabled</c>
/// flag read this cycle (R26).
/// </summary>
public sealed record ManagerDirectiveCycleContext(
    Func<CancellationToken, Task<ManagerSyncCallContext>> CallContext,
    string Origin,
    TimeSpan ServerClockOffset,
    bool ServerDirectivesEnabled);
