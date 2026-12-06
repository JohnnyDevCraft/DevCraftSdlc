using DevCraft.Core.Logging;

namespace DevCraft.Core.Automation;

/// <summary>Picks the process table and session control for the operating system the service runs on.</summary>
public static class SessionPlatform
{
    public static IProcessTable ProcessTable() =>
        OperatingSystem.IsLinux() ? new LinuxProcessTable()
        : OperatingSystem.IsMacOS() ? new MacProcessTable()
        : new WindowsProcessTable();

    public static ISessionControl SessionControl(string runLogFolder, IProcessTable table, TimeSpan grace, IServiceActivityLog? log = null)
    {
        if (OperatingSystem.IsWindows())
        {
            return new WindowsSessionControl(runLogFolder, table, log);
        }

        return new UnixSessionControl(runLogFolder, table, grace, log, windowCloser: OperatingSystem.IsMacOS() ? new MacWindowCloser() : null);
    }
}
