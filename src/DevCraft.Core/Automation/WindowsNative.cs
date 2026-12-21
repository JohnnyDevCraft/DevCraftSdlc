using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace DevCraft.Core.Automation;

/// <summary>The Windows call that reads the image path of a process with the least access right.</summary>
[SupportedOSPlatform("windows")]
internal static class WindowsNative
{
    private const uint QueryLimitedInformation = 0x1000;
    private const int LargestPath = 32 * 1024;
    private const int NoSuchProcess = 87;
    private const int CommandLineInformation = 60;
    private const int LengthMismatch = unchecked((int)0xC0000004);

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

    /// <summary>
    /// The command line of a process: empty when there is no such process, null when it could not be read. Windows 8.1 and
    /// later answer this directly, without a helper program.
    /// </summary>
    public static string? CommandLine(int pid)
    {
        var handle = OpenProcess(QueryLimitedInformation, false, pid);
        if (handle == IntPtr.Zero)
        {
            return Marshal.GetLastPInvokeError() == NoSuchProcess ? "" : null;
        }

        var buffer = IntPtr.Zero;
        try
        {
            if (NtQueryInformationProcess(handle, CommandLineInformation, IntPtr.Zero, 0, out var size) != LengthMismatch || size <= 0)
            {
                return null;
            }

            buffer = Marshal.AllocHGlobal(size);
            if (NtQueryInformationProcess(handle, CommandLineInformation, buffer, size, out _) != 0)
            {
                return null;
            }

            // A UNICODE_STRING: the length in bytes, then a pointer to the text behind it in the same buffer.
            var bytes = (ushort)Marshal.ReadInt16(buffer);
            var text = Marshal.ReadIntPtr(buffer, IntPtr.Size);
            return text == IntPtr.Zero || bytes == 0 ? null : Marshal.PtrToStringUni(text, bytes / sizeof(char));
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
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

    [DllImport("ntdll.dll", ExactSpelling = true)]
    private static extern int NtQueryInformationProcess(IntPtr handle, int informationClass, IntPtr buffer, int length, out int needed);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern uint GetLongPathNameW(string path, [Out] char[] buffer, uint size);
}
