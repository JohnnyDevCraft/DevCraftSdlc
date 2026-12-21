using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace DevCraft.Core.Automation;

/// <summary>The Windows call that reads the image path of a process with the least access right.</summary>
[SupportedOSPlatform("windows")]
internal static class WindowsNative
{
    private const uint QueryLimitedInformation = 0x1000;
    private const int LargestPath = 32 * 1024;

    /// <summary>Null when the process is gone or may not be read.</summary>
    public static string? ExecutablePath(int pid)
    {
        var handle = OpenProcess(QueryLimitedInformation, false, pid);
        if (handle == IntPtr.Zero)
        {
            return null;
        }

        try
        {
            var buffer = new char[LargestPath];
            var size = (uint)buffer.Length;
            return QueryFullProcessImageNameW(handle, 0, buffer, ref size) ? new string(buffer, 0, (int)size) : null;
        }
        finally
        {
            CloseHandle(handle);
        }
    }

    /// <summary>The path with its 8.3 short names expanded, or the path itself when it does not exist.</summary>
    public static string LongPath(string path)
    {
        var buffer = new char[LargestPath];
        var length = GetLongPathNameW(path, buffer, (uint)buffer.Length);
        return length == 0 || length > buffer.Length ? path : new string(buffer, 0, (int)length);
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, int pid);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr handle);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryFullProcessImageNameW(IntPtr handle, uint flags, [Out] char[] buffer, ref uint size);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern uint GetLongPathNameW(string path, [Out] char[] buffer, uint size);
}
