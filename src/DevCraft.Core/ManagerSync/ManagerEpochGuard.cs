using System.Text.Json;
using DevCraft.Core.Data;
using DevCraft.Core.Domain.ManagerSync;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Core.ManagerSync;

/// <summary>
/// Detects a recreated or restored database (R16, D6). The epoch lives in the state row; a marker file in the data folder
/// keeps the epoch and the highest revision. A missing state epoch, a missing or unreadable marker, a different epoch or
/// a database counter below the marker's starts a new epoch: new GUID, counter reset to the current Unix time in
/// milliseconds (so new revisions are above every old one, Research T5), acknowledged revisions cleared and every record
/// queued for a fresh revision. The marker is rewritten on every check so it follows the counter.
/// </summary>
public sealed class ManagerEpochGuard(IDbContextFactory<DevCraftDbContext> factory, string dataFolder, IClock clock)
{
    public const string MarkerFileName = "manager-sync.marker";

    private readonly string _markerPath = Path.Combine(dataFolder, MarkerFileName);

    /// <summary>Run at start and before each cycle, before the scan.</summary>
    public async Task<ManagerEpochCheck> EnsureAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        var state = await db.ManagerSyncStates.SingleOrDefaultAsync(cancellationToken);
        if (state is null)
        {
            state = new ManagerSyncState();
            db.ManagerSyncStates.Add(state);
        }

        var marker = ReadMarker();
        var reason = state.Epoch is null ? "The database has no epoch yet."
            : marker is null ? "The epoch marker in the data folder is missing or unreadable."
            : marker.Epoch != state.Epoch ? "The database epoch does not match the marker; the database was replaced or restored."
            : state.RevisionCounter < marker.Revision ? "The revision counter is below the marker's; the database was restored."
            : null;

        if (reason is not null)
        {
            await StartEpochAsync(db, state, marker, cancellationToken);
        }

        await db.SaveChangesAsync(cancellationToken);
        WriteMarker(new ManagerEpochMarker(state.Epoch!.Value, state.RevisionCounter));
        return new ManagerEpochCheck(state.Epoch.Value, reason is not null, reason);
    }

    private async Task StartEpochAsync(DevCraftDbContext db, ManagerSyncState state, ManagerEpochMarker? marker, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        state.Epoch = Guid.NewGuid();
        var unixMilliseconds = new DateTimeOffset(DateTime.SpecifyKind(now, DateTimeKind.Utc)).ToUnixTimeMilliseconds();
        state.RevisionCounter = Math.Max(unixMilliseconds, Math.Max(state.RevisionCounter, marker?.Revision ?? 0));
        state.UpdatedAt = now;

        // Live records lose their hash so the next scan gives each a revision from the new counter; tombstones get one
        // now. Nothing is acknowledged in the new epoch.
        foreach (var row in await db.ManagerSyncRecords.ToListAsync(cancellationToken))
        {
            row.AcknowledgedRevision = null;
            if (row.Deleted)
            {
                row.Revision = ++state.RevisionCounter;
            }
            else
            {
                row.DtoHash = "";
            }

            row.UpdatedAt = now;
        }
    }

    private ManagerEpochMarker? ReadMarker()
    {
        try
        {
            return File.Exists(_markerPath) ? JsonSerializer.Deserialize<ManagerEpochMarker>(File.ReadAllText(_markerPath)) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private void WriteMarker(ManagerEpochMarker marker)
    {
        Directory.CreateDirectory(dataFolder);
        var temporary = _markerPath + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(marker));
        File.Move(temporary, _markerPath, overwrite: true);
    }
}
