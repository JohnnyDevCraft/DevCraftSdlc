using System.Runtime.InteropServices;

namespace DevCraft.Core.Automation;

/// <summary>The few libc calls the Unix process table needs. Only called on Linux and macOS.</summary>
internal static class UnixNative
{
    /// <summary><c>_SC_CLK_TCK</c> on Linux.</summary>
    public const int ClockTicksName = 2;

    public const int PermissionDenied = 1;

    [DllImport("libc", SetLastError = true)]
    public static extern int kill(int pid, int sig);

    [DllImport("libc", SetLastError = true)]
    public static extern int getsid(int pid);

    [DllImport("libc")]
    public static extern uint getuid();

    [DllImport("libc", SetLastError = true)]
    public static extern long sysconf(int name);
}
