using System.Runtime.InteropServices;

namespace DevCraft.Core.Automation;

/// <summary>The kernel32 Job Object calls Windows session control needs. Only called on Windows.</summary>
internal static class WindowsJobNative
{
    public const uint ProcessSetQuotaAndTerminate = 0x0001 | 0x0100;
    public const uint ProcessQueryLimitedInformation = 0x1000;
    public const uint JobObjectAllAccess = 0x1F001F;

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    public static extern IntPtr CreateJobObject(IntPtr attributes, string name);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    public static extern IntPtr OpenJobObject(uint access, bool inherit, string name);

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern bool TerminateJobObject(IntPtr job, uint exitCode);

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern IntPtr OpenProcess(uint access, bool inherit, int processId);

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern bool CloseHandle(IntPtr handle);
}
