using System.Globalization;

namespace DevCraft.Core.Automation;

/// <summary>A process's executable and arguments from <c>/proc/&lt;pid&gt;/exe</c> and <c>/proc/&lt;pid&gt;/cmdline</c>.</summary>
public sealed class LinuxProcFiles(string procRoot)
{
    private const string DeletedMark = " (deleted)";

    /// <summary>The kernel marks the link of a replaced or deleted executable; the process still runs that file.</summary>
    public string? ExecutablePath(int pid)
    {
        try
        {
            var path = new FileInfo(PathOf(pid, "exe")).LinkTarget;
            return path is not null && path.EndsWith(DeletedMark, StringComparison.Ordinal) ? path[..^DeletedMark.Length] : path;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public IReadOnlyList<string>? Arguments(int pid)
    {
        try
        {
            var text = File.ReadAllText(PathOf(pid, "cmdline"));
            if (text.Length == 0)
            {
                return null;
            }

            return (text.EndsWith('\0') ? text[..^1] : text).Split('\0')[1..];
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private string PathOf(int pid, string file) => Path.Combine(procRoot, pid.ToString(CultureInfo.InvariantCulture), file);
}
