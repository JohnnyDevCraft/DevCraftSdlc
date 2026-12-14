using DevCraft.Core.Data;
using DevCraft.Core.Domain.ManagerSync;
using DevCraft.Core.ManagerSync.Api;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Core.ManagerSync;

/// <summary>
/// Decides whether a Completed Full or Reconciliation session may tell Manager <c>coverage_complete: true</c> (WI-151
/// TASK-093, AN-01, R12, R18a). Only when Manager advertises <see cref="ManagerSyncCapabilities.SyncInventory"/>: it pages
/// the inventory per entity type with the keyset cursor, one page in memory at a time, and declares coverage only when every
/// record Manager lists as live was processed in this session or does not exist here. A record that exists here but was not
/// processed (excluded, held, changed after the scan) forbids it, because Manager would delete its copy. Any doubt (no
/// capability, a failed read, a cursor that never ends) leaves the key out.
/// </summary>
public sealed class ManagerCoverageCheck(IManagerSyncApi api, IDbContextFactory<DevCraftDbContext> factory)
{
    /// <summary>A guard against a cursor that never ends.</summary>
    private const int MaxPagesPerType = 10_000;

    /// <summary>Returns true when coverage is proven, otherwise null (never false: Manager is simply not told).</summary>
    public async Task<bool?> CheckAsync(
        ManagerSyncCallContext context, IReadOnlyList<string> capabilities, IReadOnlySet<ManagerSyncRef> processed, CancellationToken cancellationToken = default)
    {
        if (!ManagerSyncCapabilities.Has(capabilities, ManagerSyncCapabilities.SyncInventory))
        {
            return null;
        }

        var unsent = await LocalButUnsentAsync(processed, cancellationToken);
        foreach (var type in ManagerSyncEntityTypes.DependencyOrder)
        {
            if (!await TypeCoveredAsync(context, type, unsent, cancellationToken))
            {
                return null;
            }
        }

        return true;
    }

    private async Task<bool> TypeCoveredAsync(ManagerSyncCallContext context, ManagerSyncEntityType type, HashSet<ManagerSyncRef> unsent, CancellationToken cancellationToken)
    {
        string? cursor = null;
        for (var page = 0; page < MaxPagesPerType; page++)
        {
            var result = await api.GetInventoryAsync(context, ManagerSyncEntityTypes.WireName(type), cursor, cancellationToken);
            if (!result.Succeeded || result.Value is null)
            {
                return false;
            }

            if (result.Value.Records.Any(r => r.IsLive && unsent.Contains(new ManagerSyncRef(type, r.SourceId))))
            {
                return false;
            }

            if (result.Value.NextCursor is not { Length: > 0 } next)
            {
                return true;
            }

            if (next == cursor)
            {
                return false;
            }

            cursor = next;
        }

        return false;
    }

    /// <summary>Records that exist here and were not processed in the session: tracked rows and excluded records.</summary>
    private async Task<HashSet<ManagerSyncRef>> LocalButUnsentAsync(IReadOnlySet<ManagerSyncRef> processed, CancellationToken cancellationToken)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        var rows = await db.ManagerSyncRecords.AsNoTracking()
            .Where(r => !r.Deleted)
            .Select(r => new { r.EntityType, r.SourceId })
            .ToListAsync(cancellationToken);
        var unsent = rows.Select(r => new ManagerSyncRef(r.EntityType, r.SourceId)).Where(r => !processed.Contains(r)).ToHashSet();
        var eligibility = await ManagerSyncEligibility.ReadAsync(db, cancellationToken);
        unsent.UnionWith(eligibility.Excluded);
        return unsent;
    }
}
