using DevCraft.Core.Data;
using DevCraft.Core.Domain.ManagerSync;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Core.ManagerSync;

/// <summary>
/// Updates on <c>ManagerSyncRecords</c> for the sync engine: what Manager acknowledged (R23) and what is held back with a
/// reason (R22, R25a), typed by kind (WI-151 R9). What is waiting to be sent is read by <see cref="ManagerOutbox"/>.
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
                        ManagerHoldState.Clear(row);
                    }

                    row.HoldAttempts = 0;
                    row.NextAttemptAt = null;

                    row.UpdatedAt = clock.UtcNow;
                    count++;
                }
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        return count;
    }

    /// <summary>Holds a record with a reason only; its kind is read from the text as the schema 16 upgrade does.</summary>
    public Task<bool> SetHeldAsync(ManagerSyncEntityType type, Guid id, string reason, CancellationToken cancellationToken = default) =>
        SetHeldAsync(type, id, new ManagerHold(Data.SchemaV16.Classify(reason), reason), cancellationToken);

    /// <summary>
    /// Holds a record because Manager refused it (WI-151 R9). A dependency, or a 422 without a reason code, counts one more
    /// attempt and waits <see cref="ManagerHoldRetryPolicy.Delay"/> before a parent acknowledgment may release it. A
    /// reason-coded data rejection or a 413 starts at the attempt cap: it stays until the record changes, the capability
    /// list changes or the operator retries. A 5xx hold is probed after <see cref="ManagerSyncHoldReasons.ServerErrorRetryAfter"/>,
    /// counted from now (PR #8 review 3, nit N4).
    /// </summary>
    public async Task<bool> SetHeldAsync(ManagerSyncEntityType type, Guid id, ManagerHold hold, CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        var row = await db.ManagerSyncRecords.SingleOrDefaultAsync(r => r.EntityType == type && r.SourceId == id, cancellationToken);
        if (row is null)
        {
            return false;
        }

        var now = clock.UtcNow;
        row.HeldReason = hold.Reason;
        row.HoldKind = hold.Kind;
        row.HeldParentType = hold.Parent?.EntityType;
        row.HeldParentSourceId = hold.Parent?.SourceId;
        if (hold.RetriesOnParentAck)
        {
            row.HoldAttempts = Math.Min(row.HoldAttempts + 1, ManagerHoldRetryPolicy.MaxAttempts);
            row.NextAttemptAt = now + ManagerHoldRetryPolicy.Delay(row.HoldAttempts);
        }
        else if (hold.Kind is ManagerHoldKind.Rejected or ManagerHoldKind.TooLarge)
        {
            row.HoldAttempts = ManagerHoldRetryPolicy.MaxAttempts;
            row.NextAttemptAt = null;
        }
        else
        {
            row.NextAttemptAt = hold.Kind == ManagerHoldKind.ServerError ? now + ManagerSyncHoldReasons.ServerErrorRetryAfter : null;
        }

        row.UpdatedAt = now;
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    /// <summary>
    /// Releases every data rejection and 413 hold, because Manager's capability list changed and it may now accept them
    /// (WI-151 TASK-053). Excluded rows are left alone. Returns how many were released.
    /// </summary>
    public async Task<int> ReleaseDataHoldsAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        var rows = await db.ManagerSyncRecords
            .Where(r => r.HeldReason != null && !r.Excluded && (r.HoldKind == ManagerHoldKind.Rejected || r.HoldKind == ManagerHoldKind.TooLarge))
            .ToListAsync(cancellationToken);
        foreach (var row in rows)
        {
            row.HeldReason = null;
            ManagerHoldState.Reset(row);
            row.UpdatedAt = clock.UtcNow;
        }

        await db.SaveChangesAsync(cancellationToken);
        return rows.Count;
    }

    /// <summary>Held records that are not excluded: what keeps a cycle from being complete (WI-151 TASK-100).</summary>
    public async Task<int> CountHeldAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        return await db.ManagerSyncRecords.CountAsync(r => r.HeldReason != null && !r.Excluded, cancellationToken);
    }
}
