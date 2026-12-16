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
/// so a record is released as soon as it becomes valid (R25a). Records of a local-only Project that is not opted in are
/// excluded (WI-151 R16, R17): they count as seen, their rows keep their hash and revision, and they are never sent or
/// tombstoned until the Project is eligible again.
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
            var eligibility = await ManagerSyncEligibility.ReadAsync(db, cancellationToken);
            var policy = PolicyOf(state);
            var tally = new Tally();
            var holds = new Dictionary<ManagerSyncRef, string>();
            var seen = new HashSet<ManagerSyncRef>();

            foreach (var item in items)
            {
                seen.Add(item.Ref);
                var existing = rows.GetValueOrDefault(item.Ref);
                if (eligibility.ExcludedBy(item.Ref) is { } owner)
                {
                    Exclude(existing, owner);
                    tally.Excluded++;
                    continue;
                }

                Include(existing);
                var row = Apply(db, existing, item, state, policy, holds.GetValueOrDefault, rows.GetValueOrDefault, tally);
                if (row.HeldReason is { } reason)
                {
                    holds[item.Ref] = reason;
                }
            }

            var gone = rows.Where(r => !r.Value.Deleted && !seen.Contains(r.Key)).Select(r => r.Value);
            foreach (var row in gone.OrderByDescending(r => ManagerSyncEntityTypes.Rank(r.EntityType)).ThenBy(r => r.Revision))
            {
                Gone(row, state, tally);
            }

            // A deletion held back while its Project was excluded goes out once that Project is eligible again (AN-03).
            var released = rows.Values.Where(r => r.Deleted && r.Excluded && IsEligibleProject(r.ExcludedBy, rows.GetValueOrDefault));
            foreach (var row in released.OrderByDescending(r => ManagerSyncEntityTypes.Rank(r.EntityType)).ThenBy(r => r.Revision).ToList())
            {
                Include(row);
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
                Gone(row!, state, tally);
            }
            else if ((await ManagerSyncEligibility.ReadAsync(db, cancellationToken)).ExcludedBy(item.Ref) is { } owner)
            {
                Exclude(row, owner);
            }
            else
            {
                Include(row);
                var parentHolds = await StoredHoldsAsync(db, item.Parents, cancellationToken);
                var parentRows = await ParentRowsAsync(db, item.Parents, cancellationToken);
                row = Apply(db, row, item, state, PolicyOf(state), parentHolds.GetValueOrDefault, parentRows.GetValueOrDefault, tally);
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

    /// <summary>
    /// Clears the holds of the selected rows under the scan gate (WI-151 TASK-054): hold kind, attempts and next attempt
    /// go back to none. Excluded rows are never touched. Validator holds come back on the next scan if still due. Returns
    /// how many holds were cleared.
    /// </summary>
    public Task<int> ReleaseHeldAsync(IReadOnlySet<ManagerSyncRef>? selected, CancellationToken cancellationToken = default) =>
        UnderGateAsync(async (db, _) =>
        {
            var rows = await db.ManagerSyncRecords.Where(r => r.HeldReason != null && !r.Excluded).ToListAsync(cancellationToken);
            var count = 0;
            foreach (var row in rows.Where(r => selected is null || selected.Contains(new ManagerSyncRef(r.EntityType, r.SourceId))))
            {
                row.HeldReason = null;
                ManagerHoldState.Reset(row);
                row.UpdatedAt = clock.UtcNow;
                count++;
            }

            return count;
        }, cancellationToken);

    /// <summary>
    /// Gives each selected live, not excluded, acknowledged record the next revision from the state counter, under the scan
    /// gate, so the normal push sends it again (WI-151 TASK-055). No epoch change, no ID change. A held record keeps its
    /// hold. Returns how many records will be resent.
    /// </summary>
    public Task<int> ResendAsync(Func<ManagerSyncRecord, bool> selected, CancellationToken cancellationToken = default) =>
        UnderGateAsync(async (db, state) =>
        {
            var rows = await db.ManagerSyncRecords.Where(r => !r.Deleted && !r.Excluded && r.AcknowledgedRevision != null).ToListAsync(cancellationToken);
            var now = clock.UtcNow;
            var count = 0;
            foreach (var row in rows.Where(selected).OrderBy(r => ManagerSyncEntityTypes.Rank(r.EntityType)).ThenBy(r => r.Revision))
            {
                NextRevision(row, state, now);
                count++;
            }

            return count;
        }, cancellationToken);

    private async Task<int> UnderGateAsync(Func<DevCraftDbContext, ManagerSyncState, Task<int>> work, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            await using var db = await factory.CreateDbContextAsync(cancellationToken);
            var state = await LoadStateAsync(db, cancellationToken);
            var counterBefore = state.RevisionCounter;
            var count = await work(db, state);
            await db.SaveChangesAsync(cancellationToken);
            AdvanceMarker(state, counterBefore);
            return count;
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
        ManagerSyncPolicy policy,
        Func<ManagerSyncRef, string?> parentHold,
        Func<ManagerSyncRef, ManagerSyncRecord?> rowOf,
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
        if (changed)
        {
            // A changed record starts again: Manager may accept the new data (R9).
            ManagerHoldState.Reset(row);
        }

        if (ManagerSyncValidator.CheckOwn(item.Dto, policy) is { } own)
        {
            Hold(row, own, now);
        }
        else if (!changed && KeptManagerHold(row, item, state, rowOf, now))
        {
            return row;
        }
        else if (InheritedHold(item, parentHold) is { } inherited)
        {
            Hold(row, inherited, now);
        }
        else if (previous is not null)
        {
            row.HeldReason = null;
            ManagerHoldState.Clear(row);
            row.UpdatedAt = now;
            tally.Released++;
        }

        return row;
    }

    /// <summary>
    /// A validator hold (own or inherited from a held parent), recomputed on every scan (R25a). An opted-in local-only
    /// Project on a Manager without <c>local-only-projects</c> is its own kind, so the operator can tell it apart.
    /// </summary>
    private static void Hold(ManagerSyncRecord row, string reason, DateTime now)
    {
        var kind = reason == ManagerSyncValidator.LocalOnlyNeedsUpgrade ? ManagerHoldKind.NeedsManagerUpgrade : ManagerHoldKind.Validator;
        if (row.HeldReason == reason && row.HoldKind == kind)
        {
            return;
        }

        row.HeldReason = reason;
        ManagerHoldState.Clear(row);
        row.HoldKind = kind;
        row.UpdatedAt = now;
    }

    /// <summary>
    /// Marks an existing row excluded (WI-151 TASK-079): its hold is cleared and its hash and revision stay as they are, so
    /// nothing is sent or tombstoned while it is excluded. A record never tracked gets no row at all.
    /// </summary>
    private void Exclude(ManagerSyncRecord? row, Guid owner)
    {
        if (row is null || (row.Excluded && row.ExcludedBy == owner && row.HeldReason is null))
        {
            return;
        }

        row.Excluded = true;
        row.ExcludedBy = owner;
        row.HeldReason = null;
        ManagerHoldState.Reset(row);
        row.UpdatedAt = clock.UtcNow;
    }

    /// <summary>An eligible record's row is no longer excluded; the normal hash comparison then sends what changed.</summary>
    private void Include(ManagerSyncRecord? row)
    {
        if (row is { Excluded: true })
        {
            row.Excluded = false;
            row.ExcludedBy = null;
            row.UpdatedAt = clock.UtcNow;
        }
    }

    /// <summary>
    /// A record no longer in its table. An eligible one gets a tombstone. An excluded one is marked deleted with no new
    /// revision, so no deletion is sent while its Project is excluded (AN-03).
    /// </summary>
    private void Gone(ManagerSyncRecord row, ManagerSyncState state, Tally tally)
    {
        if (!row.Excluded)
        {
            Tombstone(row, state, tally);
            return;
        }

        row.Deleted = true;
        row.DeletedAt = clock.UtcNow;
        row.UpdatedAt = clock.UtcNow;
    }

    private static bool IsEligibleProject(Guid? projectId, Func<ManagerSyncRef, ManagerSyncRecord?> rowOf) =>
        projectId is { } id && rowOf(new ManagerSyncRef(ManagerSyncEntityType.Projects, id)) is { Excluded: false, Deleted: false };

    private static ManagerSyncPolicy PolicyOf(ManagerSyncState state) => new(ManagerSyncCapabilities.Parse(state.Capabilities));

    /// <summary>
    /// Whether a hold set from a Manager answer stays, by its kind (WI-151 TASK-053). A 5xx hold is not released here when
    /// its retry window ends: <see cref="ManagerOutbox"/> sends the still-held record as a probe, and only Manager processing
    /// it releases it (PR #8 review 3, item 1). A 413 or a reason-coded data rejection stays until the record changes, the
    /// capability list changes or the operator retries. A dependency, or a 422 without a reason code (D4), is released once
    /// its backoff has passed and a parent was acknowledged after the hold, up to <see cref="ManagerHoldRetryPolicy.MaxAttempts"/>
    /// sends. A dependency whose named parent is acknowledged locally but missing on Manager gives that parent a new
    /// revision and is released with it, so the next push sends the parent and then the child (TASK-053a).
    /// </summary>
    private bool KeptManagerHold(ManagerSyncRecord row, ManagerSyncItem item, ManagerSyncState state, Func<ManagerSyncRef, ManagerSyncRecord?> rowOf, DateTime now)
    {
        if (row.HeldReason is not { } reason)
        {
            return false;
        }

        var kind = row.HoldKind == ManagerHoldKind.None ? SchemaV16.Classify(reason) : row.HoldKind;
        row.HoldKind = kind;
        switch (kind)
        {
            case ManagerHoldKind.ServerError or ManagerHoldKind.TooLarge:
                return true;
            case ManagerHoldKind.Rejected or ManagerHoldKind.Dependency when row.HoldAttempts >= ManagerHoldRetryPolicy.MaxAttempts:
                return true;
            case ManagerHoldKind.Rejected or ManagerHoldKind.Dependency when row.NextAttemptAt > now:
                return true;
            case ManagerHoldKind.Rejected:
                return !item.Parents.Any(p => AcknowledgedAfter(rowOf(p), row.UpdatedAt));
            case ManagerHoldKind.Dependency:
                var named = row.HeldParentType is { } type && row.HeldParentSourceId is { } id ? new ManagerSyncRef(type, id) : (ManagerSyncRef?)null;
                var parents = named is { } parent ? [parent] : item.Parents;
                if (parents.Any(p => AcknowledgedAfter(rowOf(p), row.UpdatedAt)))
                {
                    return false;
                }

                if (named is { } missing && rowOf(missing) is { } parentRow && IsAcknowledgedButMissing(parentRow, row.UpdatedAt))
                {
                    NextRevision(parentRow, state, now);
                    return false;
                }

                return true;
            default:
                return false;
        }
    }

    /// <summary>A parent acknowledged at its current revision after the child was held.</summary>
    /// <remarks>
    /// Known trade-off (code review N1): the acknowledgment time is read from the parent's <c>UpdatedAt</c>, which other
    /// events (an exclusion change, a validator-hold release, a hold) also move. A parent acknowledged before the child's
    /// hold can then look newly acknowledged, so the child is retried without the targeted parent resend, refused again and
    /// spends one of its <see cref="ManagerHoldRetryPolicy"/> attempts. That is bounded by the attempt cap and recovers on
    /// the next scan through <see cref="IsAcknowledgedButMissing"/>. A dedicated acknowledgment time would remove it, but
    /// needs a schema change; it is left as a follow-up rather than altering schema 16 after builds of it exist.
    /// </remarks>
    private static bool AcknowledgedAfter(ManagerSyncRecord? parent, DateTime heldAt) =>
        parent is { Deleted: false, HeldReason: null } && parent.AcknowledgedRevision == parent.Revision && parent.UpdatedAt > heldAt;

    /// <summary>
    /// A parent Manager says it lacks although it was acknowledged here before the child was refused: live, not excluded,
    /// not held and acknowledged at its current revision (TASK-053a). Never an excluded parent.
    /// </summary>
    private static bool IsAcknowledgedButMissing(ManagerSyncRecord parent, DateTime heldAt) =>
        parent is { Deleted: false, Excluded: false, HeldReason: null } && parent.AcknowledgedRevision == parent.Revision && parent.UpdatedAt <= heldAt;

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
        ManagerHoldState.Reset(row);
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

    /// <summary>The tracked sync rows of <paramref name="parents"/>, for the hold rules of a single-record scan.</summary>
    private static async Task<Dictionary<ManagerSyncRef, ManagerSyncRecord>> ParentRowsAsync(
        DevCraftDbContext db,
        IReadOnlyList<ManagerSyncRef> parents,
        CancellationToken cancellationToken)
    {
        var rows = new Dictionary<ManagerSyncRef, ManagerSyncRecord>();
        foreach (var parent in parents)
        {
            if (await db.ManagerSyncRecords.SingleOrDefaultAsync(r => r.EntityType == parent.EntityType && r.SourceId == parent.SourceId, cancellationToken) is { } row)
            {
                rows[parent] = row;
            }
        }

        return rows;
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

        public int Excluded { get; set; }

        public ManagerScanResult Result(int held) => new(Created, Changed, Deleted, Unchanged, held, Released, Excluded);
    }
}
