using DevCraft.Core.Data;
using DevCraft.Core.Domain.ManagerSync;
using DevCraft.Core.ManagerSync.Api;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Core.ManagerSync;

/// <summary>
/// Compares Manager's inventory with what this installation believes Manager holds (WI-151 TASK-056, R11). Only when Manager
/// advertises <see cref="ManagerSyncCapabilities.SyncInventory"/>: it pages <c>GET /api/v1/sync/inventory</c> per entity
/// type with the keyset cursor, one page in memory at a time, and returns the live, not excluded, acknowledged records that
/// Manager lacks or holds as deleted. It never resends anything by itself.
/// </summary>
public sealed class ManagerInventoryReader(IManagerSyncApi api, IDbContextFactory<DevCraftDbContext> factory)
{
    public const string NotOffered = "This DevCraft Manager does not offer a sync inventory, so missing records cannot be listed.";

    public const string ReadFailed = "DevCraft Manager's sync inventory could not be read. Try again later.";

    /// <summary>A guard against a cursor that never ends.</summary>
    private const int MaxPagesPerType = 10_000;

    public async Task<ManagerResendCandidates> CandidatesAsync(
        ManagerSyncCallContext context, IReadOnlyList<string> capabilities, CancellationToken cancellationToken = default)
    {
        if (!ManagerSyncCapabilities.Has(capabilities, ManagerSyncCapabilities.SyncInventory))
        {
            return ManagerResendCandidates.Unavailable(NotOffered);
        }

        var candidates = new List<ManagerSyncRef>();
        foreach (var type in ManagerSyncEntityTypes.DependencyOrder)
        {
            var local = await AcknowledgedAsync(type, cancellationToken);
            if (local.Count == 0)
            {
                continue;
            }

            string? cursor = null;
            for (var page = 0; page < MaxPagesPerType; page++)
            {
                var result = await api.GetInventoryAsync(context, ManagerSyncEntityTypes.WireName(type), cursor, cancellationToken);
                if (!result.Succeeded || result.Value is null)
                {
                    return ManagerResendCandidates.Unavailable(ReadFailed);
                }

                foreach (var record in result.Value.Records.Where(r => r.IsLive))
                {
                    local.Remove(record.SourceId);
                }

                if (result.Value.NextCursor is not { Length: > 0 } next || next == cursor)
                {
                    break;
                }

                cursor = next;
            }

            candidates.AddRange(local.Order().Select(id => new ManagerSyncRef(type, id)));
        }

        return new ManagerResendCandidates(true, null, candidates);
    }

    private async Task<HashSet<Guid>> AcknowledgedAsync(ManagerSyncEntityType type, CancellationToken cancellationToken)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        return [.. await db.ManagerSyncRecords.AsNoTracking()
            .Where(r => r.EntityType == type && !r.Deleted && !r.Excluded && r.AcknowledgedRevision != null)
            .Select(r => r.SourceId)
            .ToListAsync(cancellationToken)];
    }
}
