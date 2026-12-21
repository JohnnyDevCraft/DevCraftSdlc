namespace DevCraft.Core.ServiceControl;

public static class ServiceManagerFactory
{
    public static IServiceManager Create(ServicePaths paths, ICommandRunner? runner = null)
    {
        runner ??= new ProcessCommandRunner();
        if (OperatingSystem.IsMacOS())
        {
            return new LaunchdServiceManager(runner, paths);
        }

        return OperatingSystem.IsWindows() ? new WindowsServiceManager(runner, paths) : new SystemdServiceManager(runner, paths);
    }
}
