using DevCraft.Core.Configuration;
using DevCraft.Core.ServiceControl;

namespace DevCraft.Cli;

/// <summary>
/// The service owns the library import (R8.5, ANALYSIS-006). When it is installed but stopped, the CLI says so on start
/// instead of writing to the database itself.
/// </summary>
public static class ServiceHint
{
    public const string Stopped = "DevCraft service is stopped; run `devcraft service start` to import library updates.";

    public static string? For(IServiceManager manager)
    {
        try
        {
            return manager.Status().State == ServiceState.Stopped ? Stopped : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    public static string? ForCurrentUser()
    {
        try
        {
            var config = AppConfigStore.Load(DataFolders.AppConfigPath());
            return For(ServiceManagerFactory.Create(ServicePaths.Default(DataFolders.Resolve(config), config.Api.Port)));
        }
        catch (Exception)
        {
            return null;
        }
    }
}
