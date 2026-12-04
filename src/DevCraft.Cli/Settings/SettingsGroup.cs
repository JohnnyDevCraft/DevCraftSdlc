namespace DevCraft.Cli.Settings;

/// <summary>A group of settings edited on one form, as the UI groups them in fieldsets.</summary>
public sealed record SettingsGroup(string Title, IReadOnlyList<SettingsField> Fields);
