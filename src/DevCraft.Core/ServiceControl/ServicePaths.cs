namespace DevCraft.Core.ServiceControl;

/// <summary>Where the service binary lives, the operator's home folder, and the DevCraft data folder.</summary>
public sealed record ServicePaths(string ServiceExecutable, string HomeFolder, string DataFolder, int ApiPort = 5517)
{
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
