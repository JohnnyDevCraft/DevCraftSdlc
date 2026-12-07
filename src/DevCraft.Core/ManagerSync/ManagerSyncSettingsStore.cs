using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Data;
using DevCraft.Core.Domain.ManagerSync;
using DevCraft.Core.Secrets;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Core.ManagerSync;

/// <summary>
/// Reads and updates the single Manager settings row (D1, R2, R5, R8). The first read creates it with an installation
/// key (a new GUID) and the host name. All validation lives here, not in the endpoint. A change of the effective origin
/// is saved in one transaction with <see cref="ManagerOriginChange"/> (R3).
/// </summary>
public sealed class ManagerSyncSettingsStore(IDbContextFactory<DevCraftDbContext> factory, ManagerOriginChange originChange, IClock clock)
{
    public const int InstallationNameMaxLength = 255;
    public const int ClientIdMaxLength = 255;

    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>The origin the service connects to for these settings.</summary>
    public static string EffectiveOrigin(ManagerSyncSettings settings) =>
        settings.UseDefaultOrigin || string.IsNullOrEmpty(settings.CustomOrigin) ? ManagerSyncDefaults.DefaultOrigin : settings.CustomOrigin;

    /// <summary>Whether sync goes anywhere other than the default DevCraft Manager (security review finding 2).</summary>
    public static bool IsCustomOrigin(ManagerSyncSettings settings) =>
        !string.Equals(EffectiveOrigin(settings), ManagerSyncDefaults.DefaultOrigin, StringComparison.Ordinal);

    public async Task<ManagerSyncSettings> GetAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            await using var db = await factory.CreateDbContextAsync(cancellationToken);
            var settings = await LoadOrCreateAsync(db, cancellationToken);
            db.Entry(settings).State = EntityState.Detached;
            return settings;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<ManagerSettingsUpdateResult> UpdateAsync(ManagerSettingsRequest request, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            await using var db = await factory.CreateDbContextAsync(cancellationToken);
            var settings = await LoadOrCreateAsync(db, cancellationToken);
            var oldOrigin = EffectiveOrigin(settings);
            var directivesBefore = settings.DirectivesEnabled;
            var errors = Apply(request, settings);
            if (errors.Count > 0)
            {
                return ManagerSettingsUpdateResult.Invalid(errors);
            }

            var newOrigin = EffectiveOrigin(settings);
            var originChanged = !string.Equals(oldOrigin, newOrigin, StringComparison.Ordinal);
            if (originChanged && request.ClientIdOverride is null)
            {
                // A client ID override belongs to one server (A13); it does not follow the operator to another one.
                settings.ClientIdOverride = null;
            }

            settings.UpdatedAt = clock.UtcNow;
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
            if (originChanged)
            {
                try
                {
                    await originChange.ApplyAsync(db, settings.InstallationKey!.Value, newOrigin, cancellationToken);
                }
                catch (SecretStoreException exception)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    return ManagerSettingsUpdateResult.Refused(
                        $"The Manager URL was not changed: the stored sign-in for the old Manager could not be removed ({exception.Message}).");
                }
            }

            await transaction.CommitAsync(cancellationToken);
            db.Entry(settings).State = EntityState.Detached;
            return new ManagerSettingsUpdateResult(settings, errors, originChanged, DirectivesTurnedOn: !directivesBefore && settings.DirectivesEnabled);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Validates <paramref name="request"/> and copies it onto <paramref name="settings"/> only when it is valid.</summary>
    private static Dictionary<string, string> Apply(ManagerSettingsRequest request, ManagerSyncSettings settings)
    {
        var errors = new Dictionary<string, string>(StringComparer.Ordinal);
        var useDefault = request.UseDefaultOrigin ?? settings.UseDefaultOrigin;

        var customOrigin = settings.CustomOrigin;
        if (request.CustomOrigin is not null)
        {
            if (string.IsNullOrWhiteSpace(request.CustomOrigin))
            {
                customOrigin = null;
            }
            else
            {
                var check = ManagerOriginRules.Normalize(request.CustomOrigin);
                if (check.Ok)
                {
                    customOrigin = check.Origin;
                }
                else
                {
                    errors["customOrigin"] = check.Error!;
                }
            }
        }

        if (!useDefault && customOrigin is null && !errors.ContainsKey("customOrigin"))
        {
            errors["customOrigin"] = "Enter the Manager URL, or use the default DevCraft Manager.";
        }

        var interval = request.IntervalSeconds ?? settings.IntervalSeconds;
        if (interval < ManagerSyncDefaults.MinIntervalSeconds || interval > ManagerSyncDefaults.MaxIntervalSeconds)
        {
            errors["intervalSeconds"] = $"The sync interval must be between {ManagerSyncDefaults.MinIntervalSeconds} and {ManagerSyncDefaults.MaxIntervalSeconds} seconds.";
        }

        var clientId = request.ClientIdOverride is null ? settings.ClientIdOverride : NullIfBlank(request.ClientIdOverride);
        if (clientId is not null && (clientId.Length > ClientIdMaxLength || clientId.Any(char.IsWhiteSpace)))
        {
            errors["clientIdOverride"] = $"The client ID must be at most {ClientIdMaxLength} characters without spaces.";
        }

        var name = request.InstallationName is null ? settings.InstallationName : request.InstallationName.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > InstallationNameMaxLength)
        {
            errors["installationName"] = $"The installation name must be 1 to {InstallationNameMaxLength} characters.";
        }

        if (errors.Count > 0)
        {
            return errors;
        }

        settings.UseDefaultOrigin = useDefault;
        settings.CustomOrigin = customOrigin;
        settings.ClientIdOverride = clientId;
        settings.IntervalSeconds = interval;
        settings.DirectivesEnabled = request.DirectivesEnabled ?? settings.DirectivesEnabled;
        settings.InstallationName = name;
        return errors;
    }

    /// <summary>The tracked settings row, created or completed (installation key and name) on first read.</summary>
    private async Task<ManagerSyncSettings> LoadOrCreateAsync(DevCraftDbContext db, CancellationToken cancellationToken)
    {
        var settings = await db.ManagerSyncSettings.SingleOrDefaultAsync(s => s.Id == ManagerSyncSettings.SingletonId, cancellationToken);
        if (settings is null)
        {
            settings = new ManagerSyncSettings();
            db.ManagerSyncSettings.Add(settings);
        }

        settings.UpdatedAt = ManagerSyncTime.Utc(settings.UpdatedAt);
        if (settings.InstallationKey is not null && !string.IsNullOrWhiteSpace(settings.InstallationName))
        {
            return settings;
        }

        settings.InstallationKey ??= Guid.NewGuid();
        if (string.IsNullOrWhiteSpace(settings.InstallationName))
        {
            settings.InstallationName = DefaultInstallationName();
        }

        settings.UpdatedAt = clock.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        return settings;
    }

    private static string DefaultInstallationName()
    {
        var name = Environment.MachineName;
        if (string.IsNullOrWhiteSpace(name))
        {
            name = "DevCraft";
        }

        return name.Length > InstallationNameMaxLength ? name[..InstallationNameMaxLength] : name;
    }

    private static string? NullIfBlank(string value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
