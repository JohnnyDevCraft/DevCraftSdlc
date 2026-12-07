using DevCraft.Core.Data;
using DevCraft.Core.Domain.ManagerSync;
using DevCraft.Core.Secrets;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Core.ManagerSync;

/// <summary>
/// Resets everything tied to the old Manager origin when the effective origin changes (R3, A8): the refresh token, the
/// discovered client ID, cursors, acknowledged revisions, epoch, capabilities, clock offset and connection details. Every
/// unreported journal entry of another origin is marked <see cref="ManagerDirectiveState.Abandoned"/>, kept for audit and
/// never sent. The status becomes <see cref="ManagerSyncConnectionStatus.NotConnected"/>.
/// </summary>
public sealed class ManagerOriginChange(ISecretStore secrets, IClock clock)
{
    /// <summary>
    /// Applies the reset on <paramref name="db"/> inside the caller's transaction. The token is deleted last, after the
    /// database writes; when the secret store throws, the caller rolls back and nothing changes.
    /// </summary>
    public async Task ApplyAsync(DevCraftDbContext db, Guid installationKey, string newOrigin, CancellationToken cancellationToken = default)
    {
        var now = clock.UtcNow;
        var state = await db.ManagerSyncStates.SingleOrDefaultAsync(s => s.Id == ManagerSyncState.SingletonId, cancellationToken);
        if (state is null)
        {
            state = new ManagerSyncState();
            db.ManagerSyncStates.Add(state);
        }

        Reset(state, newOrigin, now);
        await db.SaveChangesAsync(cancellationToken);

        await db.ManagerSyncRecords
            .Where(r => r.AcknowledgedRevision != null)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.AcknowledgedRevision, (long?)null).SetProperty(r => r.UpdatedAt, now), cancellationToken);

        await db.ManagerDirectiveJournal
            .Where(j => j.Origin != newOrigin && j.State != ManagerDirectiveState.Reported && j.State != ManagerDirectiveState.Abandoned)
            .ExecuteUpdateAsync(s => s.SetProperty(j => j.State, ManagerDirectiveState.Abandoned).SetProperty(j => j.UpdatedAt, now), cancellationToken);

        secrets.Delete(ManagerSyncSecretNames.RefreshToken(installationKey));
    }

    private static void Reset(ManagerSyncState state, string newOrigin, DateTime now)
    {
        state.Origin = newOrigin;
        state.Epoch = null;
        state.ConnectionStatus = ManagerSyncConnectionStatus.NotConnected;
        state.LastPushAt = null;
        state.LastPullAt = null;
        state.NextAttemptAt = null;
        state.LastError = null;
        state.LastErrorAt = null;
        state.BackoffLevel = 0;
        state.DiscoveredClientId = null;
        state.TokenUrl = null;
        state.Capabilities = null;
        state.ProtocolVersion = null;
        state.LastCapabilityCheckAt = null;
        state.CapabilityWarning = null;
        state.ClockOffsetMilliseconds = null;
        state.Cursors = null;
        state.PendingDirectiveCount = 0;
        state.ServerDirectivesEnabled = false;
        state.UpdatedAt = now;
    }
}
