namespace DevCraft.Cli.Settings;

/// <summary>
/// One setting on the DevCraft Settings forms. <see cref="Path"/> is the dotted camelCase JSON path in
/// <c>GET /api/settings</c>; <see cref="NeedsRestart"/> marks the settings the service reads only at startup.
/// </summary>
public sealed record SettingsField(
    string Path,
    string Label,
    SettingsFieldKind Kind = SettingsFieldKind.Text,
    bool NeedsRestart = false,
    int Minimum = int.MinValue,
    int Maximum = int.MaxValue,
    IReadOnlyList<string>? Choices = null);
