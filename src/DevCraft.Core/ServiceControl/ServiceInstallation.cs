using DevCraft.Core.Configuration;

namespace DevCraft.Core.ServiceControl;

/// <summary>
/// The service of an install folder given by an installer (WI-160 R8). The command runs from the unpacked package, so
/// neither its own folder nor <c>DEVCRAFT_APPCONFIG</c> says anything about the service: it reads the settings beside its
/// executable. Nothing is created, and the folder may not exist yet.
/// </summary>
public static class ServiceInstallation
{
    public static ServicePaths Paths(string installFolder)
    {
        var folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(installFolder));
        var config = AppConfigStore.Load(Path.Combine(folder, AppConfigStore.FileName));
        var defaults = ServicePaths.Default(DataFolders.Resolve(config), config.Api.Port);
        return defaults with { ServiceExecutable = Path.Combine(folder, Path.GetFileName(defaults.ServiceExecutable)) };
    }
}
