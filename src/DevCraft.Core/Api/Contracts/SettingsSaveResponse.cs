namespace DevCraft.Core.Api.Contracts;

/// <summary><c>PUT /api/settings</c>. <see cref="RestartRequired"/> is always true; the CLI names the fields itself.</summary>
public sealed record SettingsSaveResponse(bool Ok, bool RestartRequired);
