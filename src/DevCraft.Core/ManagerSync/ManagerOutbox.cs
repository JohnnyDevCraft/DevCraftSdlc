using System.Text.Json.Nodes;
using DevCraft.Core.Data;
using DevCraft.Core.Domain.ManagerSync;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Core.ManagerSync;

/// <summary>
/// Turns <c>ManagerSyncRecords</c> rows into records ready to send, with their DTO read through the same
/// <see cref="ManagerSyncReader"/> path the scanner hashes. A live row whose current DTO no longer matches its stored hash
/// changed after the scan; it is left for the next scan to give it a new revision, so data and revision always agree.
/// A live record held for a 5xx whose retry window has ended is included as a probe (PR #8 review 3, item 1). Excluded
/// rows are never read (WI-151 TASK-080).
/// </summary>
public sealed class ManagerOutbox(IDbContextFactory<DevCraftDbContext> factory, ManagerSyncMapper mapper, IClock clock)
{
    /// <summary>Up to this many live rows are read one by one; more read every table once.</summary>
    private const int ReadOneLimit = 25;

    private readonly ManagerSyncReader _reader = new(mapper);

    /// <summary>
    /// Records Manager has not acknowledged at their revision and that are not held, tombstones included, plus the probes
    /// due now.
    /// </summary>
    public async Task<IReadOnlyList<ManagerOutgoingRecord>> PendingAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        var rows = await db.ManagerSyncRecords.AsNoTracking()
            .Where(r => r.HeldReason == null && !r.Excluded && (r.AcknowledgedRevision == null || r.Revision > r.AcknowledgedRevision))
            .ToListAsync(cancellationToken);
        return (await ToOutgoingAsync(db, [.. rows, .. await DueProbesAsync(db, cancellationToken)], cancellationToken)).Records;
    }

    /// <summary>
    /// What a Full or Reconciliation session sends: every live record that is not held, acknowledged or not, plus pending
    /// tombstones and the probes due now. The snapshot also says what is missing from it: live records changed after the
    /// scan, and live eligible records held, acknowledged before or not (WI-151 TASK-090, TASK-091). A probe is sent, so it
    /// is not counted; if Manager refuses it again the session is not fully processed anyway.
    /// </summary>
    public async Task<ManagerOutboxSnapshot> EverythingAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        var rows = await db.ManagerSyncRecords.AsNoTracking()
            .Where(r => r.HeldReason == null && !r.Excluded && (!r.Deleted || r.AcknowledgedRevision == null || r.Revision > r.AcknowledgedRevision))
            .ToListAsync(cancellationToken);
        var probes = await DueProbesAsync(db, cancellationToken);
        var held = await db.ManagerSyncRecords.CountAsync(r => r.HeldReason != null && !r.Deleted && !r.Excluded, cancellationToken);
        var snapshot = await ToOutgoingAsync(db, [.. rows, .. probes], cancellationToken);
        return snapshot with { Held = held - probes.Count };
    }

    /// <summary>Live records held for a 5xx since at least <see cref="ManagerSyncHoldReasons.ServerErrorRetryAfter"/> ago.</summary>
    private async Task<List<ManagerSyncRecord>> DueProbesAsync(DevCraftDbContext db, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var held = await db.ManagerSyncRecords.AsNoTracking()
            .Where(r => r.HeldReason == ManagerSyncHoldReasons.ServerError && !r.Deleted && !r.Excluded)
            .ToListAsync(cancellationToken);
        return [.. held.Where(r => ManagerSyncHoldReasons.IsProbeDue(r.HeldReason, r.UpdatedAt, now))];
    }

    /// <summary>The records ready to send, and the live ones left out because their data changed after the scan.</summary>
    private async Task<ManagerOutboxSnapshot> ToOutgoingAsync(DevCraftDbContext db, List<ManagerSyncRecord> rows, CancellationToken cancellationToken)
    {
        var live = rows.Where(r => !r.Deleted).ToList();
        var items = new Dictionary<ManagerSyncRef, ManagerSyncItem>();
        if (live.Count > ReadOneLimit)
        {
            foreach (var item in await _reader.ReadAllAsync(db, cancellationToken))
            {
                items[item.Ref] = item;
            }
        }
        else
        {
            foreach (var row in live)
            {
                if (await _reader.ReadOneAsync(db, row.EntityType, row.SourceId, cancellationToken) is { } item)
                {
                    items[item.Ref] = item;
                }
            }
        }

        var outgoing = new List<ManagerOutgoingRecord>(rows.Count);
        var omitted = new List<ManagerSyncRef>();
        foreach (var row in rows.OrderBy(r => ManagerSyncEntityTypes.Rank(r.EntityType)).ThenBy(r => r.Revision))
        {
            var reference = new ManagerSyncRef(row.EntityType, row.SourceId);
            if (row.Deleted)
            {
                outgoing.Add(new ManagerOutgoingRecord(reference, row.Revision, true, ManagerSyncTime.Utc(row.DeletedAt), null, null));
            }
            else if (items.TryGetValue(reference, out var item) && item.DtoHash == row.DtoHash)
            {
                var data = JsonNode.Parse(ManagerSyncCanonicalJson.Serialize(item.Dto))!.AsObject();
                outgoing.Add(new ManagerOutgoingRecord(reference, row.Revision, false, null, data, NameOf(data), item.Parents, row.HeldReason is not null));
            }
            else
            {
                omitted.Add(reference);
            }
        }

        return new ManagerOutboxSnapshot(outgoing, omitted, 0);
    }

    private static string? NameOf(JsonObject data)
    {
        foreach (var field in (string[])["name", "folder_name", "file_name", "type"])
        {
            if (data[field] is JsonValue value && value.TryGetValue<string>(out var text) && !string.IsNullOrWhiteSpace(text))
            {
                return text;
            }
        }

        return null;
    }
}
