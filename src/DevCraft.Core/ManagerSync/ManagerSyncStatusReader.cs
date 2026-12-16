using System.Text.Json;
using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Data;
using DevCraft.Core.Domain.ManagerSync;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Core.ManagerSync;

/// <summary>
/// Builds the Manager status view from stored values only (R6); it never calls Manager. Secrets are not stored in the
/// state row (D2), and the last error is redacted again on the way out (R18). Held records are listed parents first,
/// each with its display name (R22).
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
        var heldCount = await db.ManagerSyncRecords.CountAsync(r => r.HeldReason != null && !r.Excluded, cancellationToken);
        var heldRecords = await HeldRecordsAsync(db, cancellationToken);
        var eligibility = await ManagerSyncEligibility.ReadAsync(db, cancellationToken);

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
            ManagerSyncSettingsStore.IsCustomOrigin(settings),
            state.LastCycleOutcome,
            ManagerSyncTime.Utc(state.LastCycleAt),
            redactor.Redact(state.LastCycleReason),
            eligibility.Count);
    }

    /// <summary>
    /// Up to <see cref="ManagerSyncDefaults.HeldRecordListLimit"/> held records in dependency order, oldest revision first
    /// within a type, so a held parent (usually the root cause) is listed before the dependents it holds back (R22).
    /// </summary>
    private async Task<List<ManagerHeldRecordView>> HeldRecordsAsync(DevCraftDbContext db, CancellationToken cancellationToken)
    {
        var views = new List<ManagerHeldRecordView>();
        foreach (var type in ManagerSyncEntityTypes.DependencyOrder)
        {
            var remaining = ManagerSyncDefaults.HeldRecordListLimit - views.Count;
            if (remaining <= 0)
            {
                break;
            }

            var rows = await db.ManagerSyncRecords.AsNoTracking()
                .Where(r => r.EntityType == type && r.HeldReason != null && !r.Excluded)
                .OrderBy(r => r.Revision).ThenBy(r => r.SourceId)
                .Take(remaining)
                .Select(r => new { r.SourceId, r.HeldReason })
                .ToListAsync(cancellationToken);
            var names = await ManagerHeldRecordNames.ReadAsync(db, type, [.. rows.Select(r => r.SourceId)], cancellationToken);
            views.AddRange(rows.Select(r => new ManagerHeldRecordView(type, r.SourceId, redactor.Redact(r.HeldReason) ?? "", names.GetValueOrDefault(r.SourceId))));
        }

        return views;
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
