using DevCraft.Core.Automation;

namespace DevCraft.Core.ServiceControl;

public static class ServiceManagerFactory
{
    public static IServiceManager Create(ServicePaths paths, ICommandRunner? runner = null)
    {
        runner ??= new ProcessCommandRunner();
        var table = SessionPlatform.ProcessTable();
        var clock = new WaitClock();
        var sequence = new ServiceStopSequence(paths, table, LeftoverSweeper.ForCurrentPlatform(paths, table), clock);
        if (OperatingSystem.IsMacOS())
        {
            return new LaunchdServiceManager(runner, paths, sequence, clock);
        }

        return OperatingSystem.IsWindows()
            ? new WindowsServiceManager(runner, paths, table, sequence, clock)
            : new SystemdServiceManager(runner, paths, sequence);
    }
}
