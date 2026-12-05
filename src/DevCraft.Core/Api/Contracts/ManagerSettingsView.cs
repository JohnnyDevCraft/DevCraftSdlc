namespace DevCraft.Core.Api.Contracts;

/// <summary>
/// <c>GET /api/manager/settings</c>: the operator's DevCraft Manager settings (R2, R5, R7). <see cref="EffectiveOrigin"/>
/// is the origin the service connects to: <see cref="DefaultOrigin"/> while <see cref="UseDefaultOrigin"/> is on, else
/// <see cref="CustomOrigin"/>.
/// </summary>
public sealed record ManagerSettingsView(
    bool UseDefaultOrigin,
    string DefaultOrigin,
    string? CustomOrigin,
    string EffectiveOrigin,
    string? ClientIdOverride,
    int IntervalSeconds,
    bool DirectivesEnabled,
    Guid InstallationKey,
    string InstallationName,
    DateTime UpdatedAt);
