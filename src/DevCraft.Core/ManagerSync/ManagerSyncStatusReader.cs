using System.Text.Json;
using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Data;
using DevCraft.Core.Domain.ManagerSync;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Core.ManagerSync;

/// <summary>
/// Builds the Manager status view from stored values only (R6); it never calls Manager. Secrets are not stored in the
/// state row (D2), and the last error is redacted again on the way out (R18).
/// </summary>
public sealed class ManagerSyncStatusReader(
    IDbContextFactory<DevCraftDbContext> factory,
    ManagerSyncSettingsStore settingsStore,
    ManagerErrorRedactor redactor)
{
    public async Task<ManagerStatusView> ReadAsync(CancellationToken cancellationToken = default)
    {
        var settings = await settingsStore.GetAsync(cancellationToken);
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        var state = await db.ManagerSyncStates.AsNoTracking().SingleOrDefaultAsync(s => s.Id == ManagerSyncState.SingletonId, cancellationToken)
                    ?? new ManagerSyncState();
        var held = db.ManagerSyncRecords.AsNoTracking().Where(r => r.HeldReason != null);
        var heldCount = await held.CountAsync(cancellationToken);
        var heldRecords = await held
            .OrderBy(r => r.EntityType).ThenBy(r => r.SourceId)
            .Take(ManagerSyncDefaults.HeldRecordListLimit)
            .Select(r => new ManagerHeldRecordView(r.EntityType, r.SourceId, r.HeldReason!))
            .ToListAsync(cancellationToken);

        return new ManagerStatusView(
            state.ConnectionStatus,
            Account: null,
            settings.InstallationName!,
            settings.InstallationKey!.Value,
            ManagerSyncSettingsStore.EffectiveOrigin(settings),
            settings.UseDefaultOrigin,
            ManagerSyncTime.Utc(state.LastPushAt),
            ManagerSyncTime.Utc(state.LastPullAt),
            ManagerSyncTime.Utc(state.NextAttemptAt),
            state.PendingDirectiveCount,
            heldRecords,
            heldCount,
            redactor.Redact(state.LastError),
            ManagerSyncTime.Utc(state.LastErrorAt),
            ParseCapabilities(state.Capabilities),
            redactor.Redact(state.CapabilityWarning),
            settings.DirectivesEnabled,
            state.ServerDirectivesEnabled,
            ManagerSyncSettingsStore.IsCustomOrigin(settings));
    }

    /// <summary>The stored JSON array of capability names; anything unreadable reads as none.</summary>
    private static IReadOnlyList<string> ParseCapabilities(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        try
        {
            return JsonSerializer.Deserialize<List<string?>>(json)?.OfType<string>().ToList() ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
