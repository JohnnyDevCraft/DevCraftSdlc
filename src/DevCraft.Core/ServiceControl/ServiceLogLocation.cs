using System.Runtime.InteropServices;

namespace DevCraft.Core.ServiceControl;

/// <summary>Where the operator finds out why the service did not start (WI-160 R11).</summary>
public static class ServiceLogLocation
{
    public static string Describe(string dataFolder) => Describe(
        dataFolder,
        OperatingSystem.IsWindows() ? OSPlatform.Windows : OperatingSystem.IsMacOS() ? OSPlatform.OSX : OSPlatform.Linux);

    internal static string Describe(string dataFolder, OSPlatform platform)
    {
        if (platform == OSPlatform.Windows)
        {
            return dataFolder + @"\logs";
        }

        return platform == OSPlatform.OSX
            ? $"{dataFolder}/logs/service.log"
            : $"{dataFolder}/logs, or run: journalctl --user -u {SystemdServiceManager.UnitName}";
    }
}
