namespace DevCraft.Core.ServiceControl;

/// <summary>Where the service binary lives, the operator's home folder, and the DevCraft data folder.</summary>
public sealed record ServicePaths(string ServiceExecutable, string HomeFolder, string DataFolder, int ApiPort = 5517)
{
    /// <summary>The settings file the registered service reads: always the one beside its executable.</summary>
    public string AppConfigPath => Path.Combine(Path.GetDirectoryName(ServiceExecutable) ?? "", Configuration.AppConfigStore.FileName);

    public static ServicePaths Default(string dataFolder, int apiPort = 5517)
    {
        var name = OperatingSystem.IsWindows() ? "devcraft-service.exe" : "devcraft-service";
        return new ServicePaths(
            Path.Combine(AppContext.BaseDirectory, name),
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            dataFolder,
            apiPort);
    }
}
