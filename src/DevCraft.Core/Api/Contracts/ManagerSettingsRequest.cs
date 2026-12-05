namespace DevCraft.Core.Api.Contracts;

/// <summary>
/// <c>PUT /api/manager/settings</c>. A null (or missing) field keeps the saved value, so a stale or partial body cannot
/// clear anything; an empty string clears <see cref="CustomOrigin"/> or <see cref="ClientIdOverride"/>. A change of the
/// effective origin resets the connection (R3) and clears the client ID override unless this request sets one.
/// </summary>
public sealed record ManagerSettingsRequest(
    bool? UseDefaultOrigin = null,
    string? CustomOrigin = null,
    string? ClientIdOverride = null,
    int? IntervalSeconds = null,
    bool? DirectivesEnabled = null,
    string? InstallationName = null);
