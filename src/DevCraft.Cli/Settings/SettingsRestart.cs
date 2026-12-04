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

    /// <summary>Shown after a port or data-folder change: this session's URL and token file are fixed until relaunch.</summary>
    public const string Relaunch =
        "This CLI session still uses the old API port and data folder. Exit and start devcraft again to connect to the service with the new settings.";

    public const string Offer = "Restart the DevCraft service now to apply these settings?";
    public const string NotNow = "Not now";
    public const string RestartNow = "Stop and start the service";

    /// <summary>The setting's short name: its label without the hint in parentheses or after a comma.</summary>
    public static string Name(SettingsField field)
    {
        int end = field.Label.IndexOfAny(['(', ',']);
        return (end > 0 ? field.Label[..end] : field.Label).Trim();
    }

    /// <summary>True when the change moves the service: a new port or data folder (and so a new token file).</summary>
    public static bool MovesService(IEnumerable<SettingsField> restartFields) =>
        restartFields.Any(f => f.Path is SettingsGroups.DataFolder or SettingsGroups.ApiPort);

    /// <summary>
    /// S10: the service manager reads AppConfig.json, and on Windows finds <c>service.pid</c> in the data folder. When
    /// the save moves the service, build the manager now, from the settings the running service uses, so the restart
    /// stops that service instead of finding nothing in the new folder and starting a second one.
    /// </summary>
    public static Func<IServiceManager?> PinBeforeSave(IReadOnlyList<SettingsField> restartFields, Func<IServiceManager?> serviceManager)
    {
        if (!MovesService(restartFields))
        {
            return serviceManager;
        }

        // Lazy keeps a factory exception too, so the restart reports it the same way it would have.
        Lazy<IServiceManager?> pinned = new(serviceManager);
        try
        {
            _ = pinned.Value;
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException or UnauthorizedAccessException)
        {
        }

        return () => pinned.Value;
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

        if (MovesService(restartFields))
        {
            console.WriteStatus(Relaunch);
        }
    }
}
