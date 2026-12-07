using DevCraft.Core.Data;
using DevCraft.Core.Domain.ManagerSync;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Core.ManagerSync;

/// <summary>
/// Updates on <c>ManagerSyncRecords</c> for the sync engine: what Manager acknowledged (R23) and what is held back with a
/// reason (R22, R25a). What is waiting to be sent is read by <see cref="ManagerOutbox"/>.
/// </summary>
public sealed class ManagerSyncRecordStore(IDbContextFactory<DevCraftDbContext> factory, IClock clock)
{
    /// <summary>
    /// Records that Manager processed every record of one batch (it came back <c>Processed</c>) at the revision sent, in one
    /// save. A revision newer than the record's, or older than one already acknowledged, is refused. A probe's 5xx hold is
    /// released, as Manager has now processed the record (PR #8 review 3, item 1). Returns how many were acknowledged.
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
                    if (row.HeldReason == ManagerSyncHoldReasons.ServerError)
                    {
                        row.HeldReason = null;
                    }

                    row.UpdatedAt = clock.UtcNow;
                    count++;
                }
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        return count;
    }

    /// <summary>
    /// Holds a record because Manager refused it (for example a 422, a 413 or repeated 5xx). A 422 or 413 hold stays until
    /// the record changes; the scanner then tries it again. A 5xx hold is also probed after
    /// <see cref="ManagerSyncHoldReasons.ServerErrorRetryAfter"/>, counted from now (PR #8 review 3, nit N4).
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
}
