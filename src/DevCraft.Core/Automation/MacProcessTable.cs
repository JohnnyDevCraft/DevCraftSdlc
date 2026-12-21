using System.Diagnostics;
using System.Globalization;
using System.Runtime.Versioning;

namespace DevCraft.Core.Automation;

/// <summary>
/// The process table on macOS [unverified: written from documentation, confirmed only by the operator's smoke run]:
/// <c>ps</c> for parent, uid and start time, libc <c>getsid</c> for the session id, <c>ps -E</c> for the run token, and
/// libc <c>kill</c> for signals. <c>ps</c> reports start times to the second, inside the ±1 s identity tolerance.
/// </summary>
[SupportedOSPlatform("macos")]
public sealed class MacProcessTable : IProcessTable
{
    public int CurrentUid => (int)UnixNative.getuid();

    public IReadOnlyList<ProcessEntry> List() => Parse(Ps("-axo", "pid=,ppid=,uid=,stat=,lstart="));

    public ProcessEntry? Get(int pid) => Parse(Ps("-o", "pid=,ppid=,uid=,stat=,lstart=", "-p", pid.ToString(CultureInfo.InvariantCulture))).FirstOrDefault();

    public string? RunIdOf(int pid)
    {
        var text = Ps("-E", "-ww", "-o", "command=", "-p", pid.ToString(CultureInfo.InvariantCulture));
        const string key = "DEVCRAFT_RUN_ID=";
        var at = text.IndexOf(key, StringComparison.Ordinal);
        if (at < 0)
        {
            return null;
        }

        var value = text[(at + key.Length)..];
        var end = value.IndexOfAny([' ', '\n']);
        return end < 0 ? value.Trim() : value[..end];
    }

    public string? CommandLine(int pid)
    {
        var text = Ps("-ww", "-o", "command=", "-p", pid.ToString(CultureInfo.InvariantCulture)).Trim();
        return text.Length == 0 ? null : text;
    }

    /// <summary>
    /// libproc knows the full path even after the file was replaced. When the file is gone only the path as typed is left,
    /// which may be relative to the folder the process runs in.
    /// </summary>
    public string? ExecutablePath(int pid)
    {
        if (MacNative.ExecutablePath(pid) is { } path)
        {
            return path;
        }

        if (MacNative.StartArguments(pid)?.ExecutablePath is not { } typed)
        {
            return null;
        }

        return Path.IsPathRooted(typed) ? typed : MacNative.WorkingDirectory(pid) is { } folder ? Path.GetFullPath(typed, folder) : null;
    }

    public IReadOnlyList<string>? Arguments(int pid) => MacNative.StartArguments(pid)?.Arguments;

    public bool Signal(int pid, int signal) => pid > 1 && UnixNative.kill(pid, signal) == 0;

    private static List<ProcessEntry> Parse(string output)
    {
        var result = new List<ProcessEntry>();
        foreach (var line in output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var parts = line.Split(' ', 5, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 5 || parts[3].StartsWith('Z')
                || !int.TryParse(parts[0], CultureInfo.InvariantCulture, out var pid)
                || !int.TryParse(parts[1], CultureInfo.InvariantCulture, out var parent)
                || !int.TryParse(parts[2], CultureInfo.InvariantCulture, out var uid)
                || !DateTime.TryParseExact(string.Join(' ', parts[4].Split(' ', StringSplitOptions.RemoveEmptyEntries)), "ddd MMM d HH:mm:ss yyyy",
                    CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var started))
            {
                continue;
            }

            var session = UnixNative.getsid(pid);
            result.Add(new ProcessEntry(pid, parent, started.ToUniversalTime(), session < 0 ? null : session, uid));
        }

        return result;
    }

    private static string Ps(params string[] arguments)
    {
        var info = new ProcessStartInfo("/bin/ps") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (var argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        info.Environment["LC_ALL"] = "C";
        try
        {
            using var process = Process.Start(info);
            if (process is null)
            {
                return "";
            }

            var output = process.StandardOutput.ReadToEnd();
            process.WaitForExit(5000);
            return output;
        }
        catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return "";
        }
    }
}
