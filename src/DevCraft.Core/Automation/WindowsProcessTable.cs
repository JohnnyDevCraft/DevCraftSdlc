using System.Diagnostics;
using System.Globalization;

namespace DevCraft.Core.Automation;

/// <summary>
/// The process table on Windows [unverified]: PID and start time from <see cref="Process"/>, the command line through
/// <c>Get-CimInstance Win32_Process</c>. Windows has no session ids or signals here; Job Objects own the process tree
/// (<see cref="WindowsSessionControl"/>).
/// </summary>
public sealed class WindowsProcessTable : IProcessTable
{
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

    public bool Signal(int pid, int signal) => false;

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
