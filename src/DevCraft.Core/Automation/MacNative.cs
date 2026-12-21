using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;

namespace DevCraft.Core.Automation;

/// <summary>The macOS calls that read a process's executable, start arguments and working directory.</summary>
[SupportedOSPlatform("macos")]
internal static class MacNative
{
    private const int CtlKern = 1;
    private const int KernProcArgs2 = 49;

    /// <summary>The system's limit for one process's arguments and environment (<c>ARG_MAX</c>).</summary>
    private const int LargestArguments = 1024 * 1024;

    private const int LargestPath = 4 * 1024;

    /// <summary><c>PROC_PIDVNODEPATHINFO</c>: two entries (working and root folder), each 152 bytes of data and a 1024-byte path.</summary>
    private const int VnodePathInfo = 9;

    private const int VnodeInfoSize = 152;
    private const int VnodePathSize = 1024;

    /// <summary>The kernel's own full path of the executable; null when the process or its file is gone.</summary>
    public static string? ExecutablePath(int pid)
    {
        var buffer = new byte[LargestPath];
        var length = proc_pidpath(pid, buffer, (uint)buffer.Length);
        return length <= 0 ? null : Encoding.UTF8.GetString(buffer, 0, length);
    }

    public static ProcArgs? StartArguments(int pid)
    {
        var buffer = new byte[LargestArguments];
        var size = (nuint)buffer.Length;
        return sysctl([CtlKern, KernProcArgs2, pid], 3, buffer, ref size, IntPtr.Zero, 0) == 0
            ? ProcArgsParser.Parse(buffer.AsSpan(0, (int)size))
            : null;
    }

    public static string? WorkingDirectory(int pid)
    {
        var buffer = new byte[2 * (VnodeInfoSize + VnodePathSize)];
        if (proc_pidinfo(pid, VnodePathInfo, 0, buffer, buffer.Length) != buffer.Length)
        {
            return null;
        }

        var path = buffer.AsSpan(VnodeInfoSize, VnodePathSize);
        var end = path.IndexOf((byte)0);
        return end <= 0 ? null : Encoding.UTF8.GetString(path[..end]);
    }

    [DllImport("/usr/lib/libproc.dylib", SetLastError = true)]
    private static extern int proc_pidpath(int pid, [Out] byte[] buffer, uint bufferSize);

    [DllImport("/usr/lib/libproc.dylib", SetLastError = true)]
    private static extern int proc_pidinfo(int pid, int flavor, ulong arg, [Out] byte[] buffer, int bufferSize);

    [DllImport("libc", SetLastError = true)]
    private static extern int sysctl(int[] name, uint nameLength, [Out] byte[] oldValue, ref nuint oldLength, IntPtr newValue, nuint newLength);
}
