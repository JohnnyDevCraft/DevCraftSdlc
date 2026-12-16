using DevCraft.Core.Domain.ManagerSync;
using DevCraft.Core.ManagerSync.Api;

namespace DevCraft.Core.ManagerSync;

/// <summary>
/// Chooses and runs the sessions of one push (TASK-102, D4, R21, R24, R25). Normal pushes, the first upload included, are
/// <c>Incremental</c> with every pending record and tombstone. A 409 epoch conflict runs a <c>Full</c> session only when
/// Manager publishes <see cref="ManagerSyncCapabilities.SafeFullSync"/>; otherwise the conflicting types and the types
/// that depend on them are paused with <see cref="ManagerSyncMessages.FullSyncNeeded"/> until the capability appears.
/// Reconcile runs a <c>Reconciliation</c> session, again only with the capability. Pauses are kept in memory for one
/// origin; after a restart the first push meets the conflict again and pauses again. A Full or Reconciliation session is
/// Partial when anything live and eligible is held or changed after the scan, and declares coverage only through
/// <see cref="ManagerCoverageCheck"/> (WI-151 Phase 8). A 409 that is not an epoch change (for example a superseded epoch)
/// is a plain conflict: it never opens a Full session.
/// </summary>
public sealed class ManagerSyncPusher(ManagerOutbox outbox, ManagerSessionRunner runner, ManagerBatchFailureTracker tracker, ManagerCoverageCheck? coverage = null)
{
    private readonly HashSet<ManagerSyncEntityType> _paused = [];
    private readonly Lock _gate = new();
    private string? _pausedOrigin;

    /// <summary>Types not pushed until a Full sync runs.</summary>
    public IReadOnlyCollection<ManagerSyncEntityType> PausedTypes
    {
        get
        {
            lock (_gate)
            {
                return [.. _paused];
            }
        }
    }

    public async Task<ManagerPushOutcome> PushAsync(ManagerPushRequest request, CancellationToken cancellationToken = default)
    {
        var safe = ManagerSyncCapabilities.HasSafeFullSync(request.Capabilities);
        var paused = PausedFor(request.Origin);
        var sessions = new List<ManagerSessionOutcome>();
        try
        {
            if (request.Reconcile && safe)
            {
                sessions.Add(await FullAsync(request, ManagerSyncType.Reconciliation, cancellationToken));
            }
            else if (paused.Count > 0 && safe)
            {
                sessions.Add(await FullAsync(request, ManagerSyncType.Full, cancellationToken));
            }
            else
            {
                var pending = (await outbox.PendingAsync(cancellationToken)).Where(r => !paused.Contains(r.Ref.EntityType)).ToList();
                if (pending.Count > 0)
                {
                    var incremental = await runner.RunAsync(new ManagerSessionPlan(request.Context, request.Epoch, ManagerSyncType.Incremental, pending, request.HeartbeatHealthy), cancellationToken);
                    sessions.Add(incremental);
                    if (incremental.EpochConflictTypes.Count > 0)
                    {
                        if (safe)
                        {
                            sessions.Add(await FullAsync(request, ManagerSyncType.Full, cancellationToken));
                        }
                        else
                        {
                            Pause(request.Origin, incremental.EpochConflictTypes);
                        }
                    }
                }
            }
        }
        finally
        {
            if (request.HeartbeatHealthy)
            {
                tracker.KeepOnly([.. sessions.SelectMany(s => s.FailedEntityTypes)]);
            }
        }

        var refused = request.Reconcile && !safe;
        var reason = refused ? ManagerSyncMessages.ReconcileNeedsNewerManager
            : PausedFor(request.Origin).Count > 0 ? ManagerSyncMessages.FullSyncNeeded
            : null;
        var error = sessions.Select(s => s.Error).FirstOrDefault(e => e is not null && e.Kind != ManagerSyncErrorKind.EpochConflict);
        return new ManagerPushOutcome(sessions, error, reason, refused);
    }

    private async Task<ManagerSessionOutcome> FullAsync(ManagerPushRequest request, ManagerSyncType type, CancellationToken cancellationToken)
    {
        var snapshot = await outbox.EverythingAsync(cancellationToken);
        var outcome = await runner.RunAsync(
            new ManagerSessionPlan(request.Context, request.Epoch, type, snapshot.Records, request.HeartbeatHealthy, ForcePartial: snapshot.Incomplete,
                Coverage: coverage is null ? null : (processed, ct) => coverage.CheckAsync(request.Context, request.Capabilities, processed, ct)),
            cancellationToken);
        if (outcome.CompletedAs is not null && outcome.Error is null && outcome.EpochConflictTypes.Count == 0)
        {
            lock (_gate)
            {
                _paused.Clear();
            }
        }

        return outcome;
    }

    private HashSet<ManagerSyncEntityType> PausedFor(string origin)
    {
        lock (_gate)
        {
            if (!string.Equals(_pausedOrigin, origin, StringComparison.Ordinal))
            {
                _paused.Clear();
                _pausedOrigin = origin;
            }

            return [.. _paused];
        }
    }

    private void Pause(string origin, IEnumerable<ManagerSyncEntityType> conflicts)
    {
        lock (_gate)
        {
            _pausedOrigin = origin;
            foreach (var type in conflicts)
            {
                _paused.Add(type);
                _paused.UnionWith(Dependents(type));
            }
        }
    }

    /// <summary>Types whose records need a record of <paramref name="type"/> on Manager first (Research T1 order).</summary>
    private static IEnumerable<ManagerSyncEntityType> Dependents(ManagerSyncEntityType type) => type switch
    {
        ManagerSyncEntityType.Projects => [ManagerSyncEntityType.Repos, ManagerSyncEntityType.WorkItemProjects, ManagerSyncEntityType.Features, .. Dependents(ManagerSyncEntityType.Features)],
        ManagerSyncEntityType.RepoGroups => [ManagerSyncEntityType.Repos, .. Dependents(ManagerSyncEntityType.Repos)],
        ManagerSyncEntityType.Repos => [ManagerSyncEntityType.Features, .. Dependents(ManagerSyncEntityType.Features)],
        ManagerSyncEntityType.WorkItems => [ManagerSyncEntityType.WorkItemProjects, ManagerSyncEntityType.Features, .. Dependents(ManagerSyncEntityType.Features)],
        ManagerSyncEntityType.Features => [ManagerSyncEntityType.FeatureDocs, ManagerSyncEntityType.FeatureLogs],
        _ => [],
    };
}
