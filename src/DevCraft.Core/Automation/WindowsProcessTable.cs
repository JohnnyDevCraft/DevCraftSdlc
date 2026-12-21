using System.Diagnostics;
using System.Globalization;

namespace DevCraft.Core.Automation;

/// <summary>
/// The process table on Windows [unverified]: PID and start time from <see cref="Process"/>, the command line through
/// <c>Get-CimInstance Win32_Process</c>. Windows has no session ids or signals here; Job Objects own the process tree
/// (<see cref="WindowsSessionControl"/>).
/// </summary>
/// <param name="native">Reads one command line without a helper: empty for no such process, null when it could not.</param>
public sealed class WindowsProcessTable(
    Func<string, CancellationToken, Task<string?>>? query = null, TimeSpan? queryLimit = null, Func<int, string?>? native = null) : IProcessTable
{
    /// <summary>The longest the command lines of any number of processes may take to read (WI-160 A5).</summary>
    public static readonly TimeSpan QueryLimit = TimeSpan.FromSeconds(10);

    private readonly Func<string, CancellationToken, Task<string?>> _query = query ?? PowerShellAsync;
    private readonly TimeSpan _queryLimit = queryLimit ?? QueryLimit;
    private readonly Func<int, string?> _native = native ?? (query is null && OperatingSystem.IsWindows() ? WindowsNative.CommandLine : _ => null);

    public int CurrentUid => 0;

    public IReadOnlyList<ProcessEntry> List() =>
        Process.GetProcesses().Select(p => Entry(p)).Where(e => e is not null).Select(e => e!).ToList();

    public ProcessEntry? Get(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            return Entry(process);
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
        {
            return null;
        }
    }

    public string? RunIdOf(int pid) => null;

    public string? CommandLine(int pid)
    {
        var info = new ProcessStartInfo("powershell.exe") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        foreach (var argument in new[] { "-NoLogo", "-NoProfile", "-NonInteractive", "-Command",
                     $"(Get-CimInstance Win32_Process -Filter 'ProcessId={pid.ToString(CultureInfo.InvariantCulture)}').CommandLine" })
        {
            info.ArgumentList.Add(argument);
        }

        try
        {
            using var process = Process.Start(info);
            if (process is null)
            {
                return null;
            }

            var output = process.StandardOutput.ReadToEnd().Trim();
            process.WaitForExit(10000);
            return output.Length == 0 ? null : output;
        }
        catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return null;
        }
    }

    public string? ExecutablePath(int pid) => OperatingSystem.IsWindows() ? WindowsNative.ExecutablePath(pid) : null;

    public IReadOnlyList<string>? Arguments(int pid) => Arguments([pid])[pid];

    /// <summary>
    /// Read natively; what that cannot read goes into one query for all, because every PowerShell start costs a second or, on a
    /// busy computer, much more.
    /// </summary>
    public IReadOnlyDictionary<int, IReadOnlyList<string>?> Arguments(IReadOnlyCollection<int> pids)
    {
        var result = pids.Distinct().ToDictionary(pid => pid, _ => (IReadOnlyList<string>?)null);
        var unread = new List<int>();
        foreach (var pid in result.Keys.ToList())
        {
            if (_native(pid) is { } commandLine)
            {
                result[pid] = WindowsCommandLine.Arguments(commandLine);
            }
            else
            {
                unread.Add(pid);
            }
        }

        if (unread.Count == 0)
        {
            return result;
        }

        var filter = string.Join(" OR ", unread.Select(pid => "ProcessId=" + pid.ToString(CultureInfo.InvariantCulture)));
        var output = Query($"Get-CimInstance Win32_Process -Filter '{filter}' | ForEach-Object {{ '{{0}}|{{1}}' -f $_.ProcessId, $_.CommandLine }}");
        foreach (var line in (output ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var bar = line.IndexOf('|');
            if (bar > 0 && int.TryParse(line[..bar], CultureInfo.InvariantCulture, out var pid) && result.ContainsKey(pid))
            {
                result[pid] = WindowsCommandLine.Arguments(line[(bar + 1)..]);
            }
        }

        return result;
    }

    public bool Signal(int pid, int signal) => false;

    /// <summary>Null when the helper failed or did not answer in time; canceling ends it.</summary>
    private string? Query(string script)
    {
        using var cancel = new CancellationTokenSource();
        try
        {
            return _query(script, cancel.Token).WaitAsync(_queryLimit).GetAwaiter().GetResult();
        }
        catch (Exception exception) when (exception is TimeoutException or System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            cancel.Cancel();
            return null;
        }
    }

    private static async Task<string?> PowerShellAsync(string script, CancellationToken cancellationToken)
    {
        var info = new ProcessStartInfo("powershell.exe") { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true };
        foreach (var argument in new[] { "-NoLogo", "-NoProfile", "-NonInteractive", "-Command", script })
        {
            info.ArgumentList.Add(argument);
        }

        using var process = Process.Start(info);
        if (process is null)
        {
            return null;
        }

        try
        {
            return await process.StandardOutput.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            process.Kill();
            return null;
        }
    }

    private static ProcessEntry? Entry(Process process)
    {
        try
        {
            return new ProcessEntry(process.Id, 0, process.StartTime.ToUniversalTime(), null, 0);
        }
        catch (Exception exception) when (exception is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException)
        {
            return null;
        }
        finally
        {
            process.Dispose();
        }
    }
}
