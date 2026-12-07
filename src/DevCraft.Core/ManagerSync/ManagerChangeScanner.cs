using DevCraft.Core.Data;
using DevCraft.Core.Domain.ManagerSync;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Core.ManagerSync;

/// <summary>
/// Finds every created, changed and deleted synced record by hashing its allowlisted DTO and comparing with
/// <c>ManagerSyncRecords</c> (Research T6 option B, R19). Cascades, foreign keys set to null and writes from other
/// processes are seen because the tables themselves are read, with a fresh context per scan. Revisions come from the
/// state counter and are saved in the same transaction as the records (R20); after each such save the epoch marker is
/// moved to the new counter so it never trails it (R16). Holds are worked out again on every scan,
/// so a record is released as soon as it becomes valid (R25a).
/// </summary>
public sealed class ManagerChangeScanner(
    IDbContextFactory<DevCraftDbContext> factory,
    ManagerSyncMapper mapper,
    IClock clock,
    ManagerEpochMarkerFile? markerFile = null)
{
    private readonly ManagerSyncReader _reader = new(mapper);
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>Scans all eight tables.</summary>
    public async Task<ManagerScanResult> ScanAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            await using var db = await factory.CreateDbContextAsync(cancellationToken);
            var items = await _reader.ReadAllAsync(db, cancellationToken);
            var rows = (await db.ManagerSyncRecords.ToListAsync(cancellationToken)).ToDictionary(r => new ManagerSyncRef(r.EntityType, r.SourceId));
            var state = await LoadStateAsync(db, cancellationToken);
            var counterBefore = state.RevisionCounter;
            var tally = new Tally();
            var holds = new Dictionary<ManagerSyncRef, string>();
            var seen = new HashSet<ManagerSyncRef>();

            foreach (var item in items)
            {
                seen.Add(item.Ref);
                var row = Apply(db, rows.GetValueOrDefault(item.Ref), item, state, holds.GetValueOrDefault, tally);
                if (row.HeldReason is { } reason)
                {
                    holds[item.Ref] = reason;
                }
            }

            var gone = rows.Where(r => !r.Value.Deleted && !seen.Contains(r.Key)).Select(r => r.Value);
            foreach (var row in gone.OrderByDescending(r => ManagerSyncEntityTypes.Rank(r.EntityType)).ThenBy(r => r.Revision))
            {
                Tombstone(row, state, tally);
            }

            await db.SaveChangesAsync(cancellationToken);
            AdvanceMarker(state, counterBefore);
            return tally.Result(holds.Count);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Scans one record the same way a full scan would (A10), so a directive's stale check compares against a current
    /// revision. Returns the record's row after the scan, or null when the record never existed.
    /// </summary>
    public async Task<ManagerSyncRecord?> ScanOneAsync(ManagerSyncEntityType type, Guid id, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            await using var db = await factory.CreateDbContextAsync(cancellationToken);
            var item = await _reader.ReadOneAsync(db, type, id, cancellationToken);
            var row = await db.ManagerSyncRecords.SingleOrDefaultAsync(r => r.EntityType == type && r.SourceId == id, cancellationToken);
            if (item is null && (row is null || row.Deleted))
            {
                return row;
            }

            var state = await LoadStateAsync(db, cancellationToken);
            var counterBefore = state.RevisionCounter;
            var tally = new Tally();
            if (item is null)
            {
                Tombstone(row!, state, tally);
            }
            else
            {
                var parentHolds = await StoredHoldsAsync(db, item.Parents, cancellationToken);
                row = Apply(db, row, item, state, parentHolds.GetValueOrDefault, tally);
            }

            await db.SaveChangesAsync(cancellationToken);
            AdvanceMarker(state, counterBefore);
            return row;
        }
        finally
        {
            _gate.Release();
        }
    }

    private ManagerSyncRecord Apply(
        DevCraftDbContext db,
        ManagerSyncRecord? row,
        ManagerSyncItem item,
        ManagerSyncState state,
        Func<ManagerSyncRef, string?> parentHold,
        Tally tally)
    {
        var now = clock.UtcNow;
        bool changed;
        if (row is null)
        {
            row = new ManagerSyncRecord { EntityType = item.Ref.EntityType, SourceId = item.Ref.SourceId, DtoHash = item.DtoHash };
            db.ManagerSyncRecords.Add(row);
            NextRevision(row, state, now);
            tally.Created++;
            changed = true;
        }
        else if (row.Deleted || row.DtoHash != item.DtoHash)
        {
            if (row.Deleted)
            {
                tally.Created++;
            }
            else
            {
                tally.Changed++;
            }

            row.DtoHash = item.DtoHash;
            row.Deleted = false;
            row.DeletedAt = null;
            NextRevision(row, state, now);
            changed = true;
        }
        else
        {
            tally.Unchanged++;
            changed = false;
        }

        var previous = row.HeldReason;
        var reason = ManagerSyncValidator.CheckOwn(item.Dto) ?? KeptServerHold(row, changed, now) ?? InheritedHold(item, parentHold);
        if (reason != previous)
        {
            row.HeldReason = reason;
            row.UpdatedAt = now;
            if (reason is null)
            {
                tally.Released++;
            }
        }

        return row;
    }

    /// <summary>
    /// A hold set from a Manager response stays until the record changes; validator holds are recomputed. A 5xx hold is
    /// also released once <see cref="ManagerSyncHoldReasons.ServerErrorRetryAfter"/> has passed since it was set, so a
    /// record held during a server fault is sent again after Manager is fixed without anyone editing it.
    /// </summary>
    private static string? KeptServerHold(ManagerSyncRecord row, bool changed, DateTime now)
    {
        var previous = row.HeldReason;
        if (previous is null || changed || ManagerSyncValidator.IsValidatorReason(previous))
        {
            return null;
        }

        return previous == ManagerSyncHoldReasons.ServerError && now - row.UpdatedAt >= ManagerSyncHoldReasons.ServerErrorRetryAfter ? null : previous;
    }

    private static string? InheritedHold(ManagerSyncItem item, Func<ManagerSyncRef, string?> parentHold)
    {
        foreach (var parent in item.Parents)
        {
            if (parentHold(parent) is { } reason)
            {
                return ManagerSyncValidator.ForDependent(parent.EntityType, reason);
            }
        }

        return null;
    }

    private void Tombstone(ManagerSyncRecord row, ManagerSyncState state, Tally tally)
    {
        var now = clock.UtcNow;
        row.Deleted = true;
        row.DeletedAt = now;
        row.HeldReason = null;
        NextRevision(row, state, now);
        tally.Deleted++;
    }

    /// <summary>Moves the epoch marker to the saved counter when this save handed out revisions (R16, R20).</summary>
    private void AdvanceMarker(ManagerSyncState state, long counterBefore)
    {
        if (markerFile is not null && state.Epoch is { } epoch && state.RevisionCounter > counterBefore)
        {
            markerFile.Advance(epoch, counterBefore, state.RevisionCounter);
        }
    }

    private static void NextRevision(ManagerSyncRecord row, ManagerSyncState state, DateTime now)
    {
        state.RevisionCounter++;
        state.UpdatedAt = now;
        row.Revision = state.RevisionCounter;
        row.UpdatedAt = now;
    }

    /// <summary>The state row; created with a zero counter when missing (the epoch guard normally creates it first).</summary>
    private static async Task<ManagerSyncState> LoadStateAsync(DevCraftDbContext db, CancellationToken cancellationToken)
    {
        var state = await db.ManagerSyncStates.SingleOrDefaultAsync(cancellationToken);
        if (state is null)
        {
            state = new ManagerSyncState();
            db.ManagerSyncStates.Add(state);
        }

        return state;
    }

    private static async Task<Dictionary<ManagerSyncRef, string>> StoredHoldsAsync(
        DevCraftDbContext db,
        IReadOnlyList<ManagerSyncRef> parents,
        CancellationToken cancellationToken)
    {
        var holds = new Dictionary<ManagerSyncRef, string>();
        foreach (var parent in parents)
        {
            var reason = await db.ManagerSyncRecords
                .Where(r => r.EntityType == parent.EntityType && r.SourceId == parent.SourceId && !r.Deleted)
                .Select(r => r.HeldReason)
                .SingleOrDefaultAsync(cancellationToken);
            if (reason is not null)
            {
                holds[parent] = reason;
            }
        }

        return holds;
    }

    private sealed class Tally
    {
        public int Created { get; set; }

        public int Changed { get; set; }

        public int Deleted { get; set; }

        public int Unchanged { get; set; }

        public int Released { get; set; }

        public ManagerScanResult Result(int held) => new(Created, Changed, Deleted, Unchanged, held, Released);
    }
}
