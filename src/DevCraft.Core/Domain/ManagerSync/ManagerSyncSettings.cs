namespace DevCraft.Core.Domain.ManagerSync;

/// <summary>
/// The operator's Manager settings: one row, kept in the database rather than <c>AppConfig.json</c> so a general settings
/// save cannot clear them (D1, R1, R8).
/// </summary>
public class ManagerSyncSettings
{
    public const int SingletonId = 1;
    public const int DefaultIntervalSeconds = 60;

    public int Id { get; set; } = SingletonId;

    /// <summary>Connect to the default Manager origin; <see cref="CustomOrigin"/> is ignored while this is on (R2).</summary>
    public bool UseDefaultOrigin { get; set; } = true;

    /// <summary>An operator-entered HTTPS origin, without a trailing slash.</summary>
    public string? CustomOrigin { get; set; }

    /// <summary>A public client ID that replaces the discovered one (A13).</summary>
    public string? ClientIdOverride { get; set; }

    public int IntervalSeconds { get; set; } = DefaultIntervalSeconds;

    /// <summary>The local opt-in for remote directives; off by default (R26).</summary>
    public bool DirectivesEnabled { get; set; }

    /// <summary>The installation key sent to Manager; generated on first read (lowercase GUID).</summary>
    public Guid? InstallationKey { get; set; }

    /// <summary>The installation name shown on Manager; defaults to the host name on first read.</summary>
    public string? InstallationName { get; set; }

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
