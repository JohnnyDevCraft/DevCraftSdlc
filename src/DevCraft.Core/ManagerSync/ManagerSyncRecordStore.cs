using DevCraft.Core.Data;
using DevCraft.Core.Domain.ManagerSync;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Core.ManagerSync;

/// <summary>
/// Queries and updates on <c>ManagerSyncRecords</c> for the sync engine and status: what is waiting to be sent, what
/// Manager acknowledged (R23), and what is held back with a reason (R22, R25a).
/// </summary>
public sealed class ManagerSyncRecordStore(IDbContextFactory<DevCraftDbContext> factory, IClock clock)
{
    /// <summary>Records whose revision Manager has not acknowledged and that are not held, in dependency order, then revision.</summary>
    public async Task<IReadOnlyList<ManagerSyncRecord>> PendingAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        var rows = await db.ManagerSyncRecords.AsNoTracking()
            .Where(r => r.HeldReason == null && (r.AcknowledgedRevision == null || r.Revision > r.AcknowledgedRevision))
            .ToListAsync(cancellationToken);
        return InDependencyOrder(rows);
    }

    /// <summary>Held records with their reasons, for UI and CLI status.</summary>
    public async Task<IReadOnlyList<ManagerSyncRecord>> HeldAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        var rows = await db.ManagerSyncRecords.AsNoTracking().Where(r => r.HeldReason != null).ToListAsync(cancellationToken);
        return InDependencyOrder(rows);
    }

    /// <summary>
    /// Records that Manager processed <paramref name="revision"/> (its batch came back <c>Processed</c>). A revision newer
    /// than the record's, or older than one already acknowledged, is refused and returns false.
    /// </summary>
    public async Task<bool> MarkAcknowledgedAsync(ManagerSyncEntityType type, Guid id, long revision, CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        var row = await db.ManagerSyncRecords.SingleOrDefaultAsync(r => r.EntityType == type && r.SourceId == id, cancellationToken);
        if (row is null || revision > row.Revision || revision < (row.AcknowledgedRevision ?? long.MinValue))
        {
            return false;
        }

        row.AcknowledgedRevision = revision;
        row.UpdatedAt = clock.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    /// <summary>
    /// <see cref="MarkAcknowledgedAsync(ManagerSyncEntityType, Guid, long, CancellationToken)"/> for every record of one
    /// processed batch, in one save. Returns how many were acknowledged.
    /// </summary>
    public async Task<int> MarkAcknowledgedAsync(IReadOnlyList<(ManagerSyncRef Ref, long Revision)> sent, CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        var count = 0;
        foreach (var group in sent.GroupBy(s => s.Ref.EntityType))
        {
            var ids = group.Select(s => s.Ref.SourceId).ToList();
            var rows = await db.ManagerSyncRecords.Where(r => r.EntityType == group.Key && ids.Contains(r.SourceId)).ToDictionaryAsync(r => r.SourceId, cancellationToken);
            foreach (var (reference, revision) in group)
            {
                if (rows.TryGetValue(reference.SourceId, out var row) && revision <= row.Revision && revision >= (row.AcknowledgedRevision ?? long.MinValue))
                {
                    row.AcknowledgedRevision = revision;
                    row.UpdatedAt = clock.UtcNow;
                    count++;
                }
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        return count;
    }

    /// <summary>
    /// Holds a record because Manager refused it (for example a 422, a 413 or repeated 5xx). The hold stays until the record
    /// changes; the scanner then tries it again.
    /// </summary>
    public async Task<bool> SetHeldAsync(ManagerSyncEntityType type, Guid id, string reason, CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        var row = await db.ManagerSyncRecords.SingleOrDefaultAsync(r => r.EntityType == type && r.SourceId == id, cancellationToken);
        if (row is null)
        {
            return false;
        }

        row.HeldReason = reason;
        row.UpdatedAt = clock.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    private static List<ManagerSyncRecord> InDependencyOrder(IEnumerable<ManagerSyncRecord> rows) =>
        [.. rows.OrderBy(r => ManagerSyncEntityTypes.Rank(r.EntityType)).ThenBy(r => r.Revision)];
}
