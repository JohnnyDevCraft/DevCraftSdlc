namespace DevCraft.Cli.Settings;

/// <summary>What one settings form did: whether it saved, which paths it changed and which of them need a restart.</summary>
public sealed record SettingsSaveOutcome(bool Saved, IReadOnlyList<string> EditedPaths, IReadOnlyList<string> RestartPaths)
{
    public static readonly SettingsSaveOutcome None = new(false, [], []);
}
