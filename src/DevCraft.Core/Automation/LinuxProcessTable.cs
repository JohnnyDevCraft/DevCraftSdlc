using System.Globalization;
using System.Runtime.Versioning;

namespace DevCraft.Core.Automation;

/// <summary>
/// The process table on Linux, read from <c>/proc</c>: parent, session id and start time from <c>stat</c>, the real uid
/// from <c>status</c>, the run token from <c>environ</c> (readable only for the service's own user) and signals through
/// libc <c>kill</c>.
/// </summary>
[SupportedOSPlatform("linux")]
public sealed class LinuxProcessTable(string procRoot = "/proc") : IProcessTable
{
    private readonly Lazy<DateTime> _bootTime = new(() => ReadBootTime(procRoot));
    private readonly Lazy<long> _ticks = new(() => Math.Max(1, UnixNative.sysconf(UnixNative.ClockTicksName)));

    private readonly LinuxProcFiles _files = new(procRoot);

    public int CurrentUid => (int)UnixNative.getuid();

    public IReadOnlyList<ProcessEntry> List()
    {
        var result = new List<ProcessEntry>();
        foreach (var folder in Directory.EnumerateDirectories(procRoot))
        {
            if (int.TryParse(Path.GetFileName(folder), NumberStyles.None, CultureInfo.InvariantCulture, out var pid) && Get(pid) is { } entry)
            {
                result.Add(entry);
            }
        }

        return result;
    }

    public ProcessEntry? Get(int pid)
    {
        try
        {
            var stat = File.ReadAllText(Path.Combine(procRoot, pid.ToString(CultureInfo.InvariantCulture), "stat"));
            // The command name is in parentheses and may contain spaces or parentheses itself.
            var fields = stat[(stat.LastIndexOf(')') + 2)..].Split(' ');
            if (fields[0] is "Z" or "X")
            {
                return null;
            }

            var parent = int.Parse(fields[1], CultureInfo.InvariantCulture);
            var session = int.Parse(fields[3], CultureInfo.InvariantCulture);
            var startTicks = long.Parse(fields[19], CultureInfo.InvariantCulture);
            var started = _bootTime.Value.AddSeconds((double)startTicks / _ticks.Value);
            return new ProcessEntry(pid, parent, started, session, ReadUid(pid));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or FormatException or IndexOutOfRangeException or ArgumentOutOfRangeException)
        {
            return null;
        }
    }

    public string? RunIdOf(int pid)
    {
        try
        {
            var environ = File.ReadAllText(Path.Combine(procRoot, pid.ToString(CultureInfo.InvariantCulture), "environ"));
            const string key = "DEVCRAFT_RUN_ID=";
            return environ.Split('\0').FirstOrDefault(v => v.StartsWith(key, StringComparison.Ordinal))?[key.Length..];
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public string? CommandLine(int pid)
    {
        try
        {
            return File.ReadAllText(Path.Combine(procRoot, pid.ToString(CultureInfo.InvariantCulture), "cmdline")).Replace('\0', ' ').Trim();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public string? ExecutablePath(int pid) => _files.ExecutablePath(pid);

    public IReadOnlyList<string>? Arguments(int pid) => _files.Arguments(pid);

    public bool Signal(int pid, int signal) => pid > 1 && UnixNative.kill(pid, signal) == 0;

    private int ReadUid(int pid)
    {
        foreach (var line in File.ReadLines(Path.Combine(procRoot, pid.ToString(CultureInfo.InvariantCulture), "status")))
        {
            if (line.StartsWith("Uid:", StringComparison.Ordinal))
            {
                return int.Parse(line["Uid:".Length..].Split('\t', StringSplitOptions.RemoveEmptyEntries)[0].Trim(), CultureInfo.InvariantCulture);
            }
        }

        return -1;
    }

    private static DateTime ReadBootTime(string procRoot)
    {
        foreach (var line in File.ReadLines(Path.Combine(procRoot, "stat")))
        {
            if (line.StartsWith("btime ", StringComparison.Ordinal))
            {
                return DateTime.UnixEpoch.AddSeconds(long.Parse(line[6..].Trim(), CultureInfo.InvariantCulture));
            }
        }

        throw new IOException("/proc/stat has no btime line.");
    }
}
