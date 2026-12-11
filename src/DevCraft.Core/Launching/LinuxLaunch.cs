using System.Diagnostics;
using DevCraft.Core.Automation;

namespace DevCraft.Core.Launching;

/// <summary>
/// Prepares a Linux launch the way agent terminals are opened (WI-143 R1.12): display variables from the session or the
/// systemd user manager, and a <c>systemd-run --user --scope</c> wrapper under systemd so the window is not stopped
/// with the service.
/// </summary>
public static class LinuxLaunch
{
    /// <summary>The launch to start and the variables to add, or the actionable reason there is no graphical session.</summary>
    public static (DetachedLaunch? Launch, Dictionary<string, string> Variables, string? Error) Prepare(
        DetachedLaunch launch,
        Func<string, string?> environment,
        Func<string?> showEnvironment,
        Func<string, bool> onPath,
        Func<bool> scopeWorks)
    {
        var (variables, error) = LinuxDisplay.Resolve(environment, showEnvironment);
        if (error is not null)
        {
            return (null, variables, error);
        }

        var (file, arguments) = TerminalScope.Wrap(new TerminalLaunch(launch.File, [.. launch.Arguments]), environment, onPath);
        if (file != launch.File && scopeWorks())
        {
            return (launch with { File = file, Arguments = arguments }, variables, null);
        }

        return (launch, variables, null);
    }

    /// <summary><c>systemctl --user show-environment</c>, or null when it cannot be read.</summary>
    public static string? SystemdEnvironment()
    {
        try
        {
            var info = new ProcessStartInfo("systemctl") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
            info.ArgumentList.Add("--user");
            info.ArgumentList.Add("show-environment");
            using var process = Process.Start(info);
            if (process is null)
            {
                return null;
            }

            var output = process.StandardOutput.ReadToEnd();
            return process.WaitForExit(TimeSpan.FromSeconds(5)) && process.ExitCode == 0 ? output : null;
        }
        catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return null;
        }
    }
}
