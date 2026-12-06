namespace DevCraft.Core.Api.Contracts;

/// <summary>
/// <c>PUT /api/manager/settings</c>: the saved settings. <see cref="OriginChanged"/> is true when the effective origin
/// changed, which disconnected the old Manager and needs a new Connect (R3).
/// </summary>
public sealed record ManagerSettingsSaveResponse(bool Ok, bool OriginChanged, ManagerSettingsView Settings);
