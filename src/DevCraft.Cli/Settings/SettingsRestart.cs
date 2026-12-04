using DevCraft.Core.ServiceControl;

namespace DevCraft.Cli.Settings;

/// <summary>
/// Tells the operator which saved settings need a service restart (TASK-090, AN-09) and offers to stop and start the
/// service. Settings that apply live are never named.
/// </summary>
public static class SettingsRestart
{
    public const string DataFolderWarning =
        "The data folder holds the API token file (api-token) and the default SQLite database (devcraft.db); both move with it. " +
        "Copy them to the new folder before restarting, or the service starts with a new token and an empty database.";

    public const string Offer = "Restart the DevCraft service now to apply these settings?";
    public const string NotNow = "Not now";
    public const string RestartNow = "Stop and start the service";

    /// <summary>The setting's short name: its label without the hint in parentheses or after a comma.</summary>
    public static string Name(SettingsField field)
    {
        int end = field.Label.IndexOfAny(['(', ',']);
        return (end > 0 ? field.Label[..end] : field.Label).Trim();
    }

    /// <summary>Names the restart fields, warns about the data folder, and offers stop and start.</summary>
    public static void Announce(IConsoleInteraction console, IReadOnlyList<SettingsField> restartFields, Func<IServiceManager?> serviceManager)
    {
        if (restartFields.Count == 0)
        {
            return;
        }

        console.WriteStatus($"These settings take effect after the service restarts: {string.Join(", ", restartFields.Select(Name))}.");
        if (restartFields.Any(f => f.Path == SettingsGroups.DataFolder))
        {
            console.WriteStatus(DataFolderWarning);
        }

        if (console.Select(Offer, [NotNow, RestartNow]) == RestartNow)
        {
            ServiceControlScreen.Restart(console, serviceManager);
        }
    }
}
