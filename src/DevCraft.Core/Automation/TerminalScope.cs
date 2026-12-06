using System.Diagnostics;

namespace DevCraft.Core.Automation;

/// <summary>
/// Starts a Linux terminal outside the service's cgroup when the service runs under systemd (beta.13 smoke, Issues
/// I10). A terminal application that the service starts as its first instance (Ptyxis does this when none is running)
/// would otherwise sit in the service's cgroup, and systemd kills it when the service stops, which closes AI Assistance
/// windows and any window the operator opened in that instance (Spec R5.6, R6.1). Agent sessions are still stopped by
/// DevCraft's own session sweep, which does not depend on the cgroup.
/// </summary>
public static class TerminalScope
{
    public static (string File, string[] Arguments) Wrap(TerminalLaunch launch, Func<string, string?> environment, Func<string, bool> onPath)
    {
        // systemd sets INVOCATION_ID for every unit it starts, including the transient smoke unit.
        if (string.IsNullOrEmpty(environment("INVOCATION_ID")) || !onPath("systemd-run"))
        {
            return (launch.File, launch.Arguments);
        }

        return ("systemd-run", ["--user", "--scope", "--quiet", "--collect", "--", launch.File, .. launch.Arguments]);
    }

    /// <summary>
    /// Opens the terminal through <see cref="Wrap"/>. The plain start is used only when systemd-run cannot create a user
    /// scope at all (the probe, run once), never after a scoped start failed: <c>systemd-run --scope</c> passes the
    /// terminal's own exit code through, so a failure there may come after the window opened, and a second start would
    /// run the same script twice (code review #2).
    /// </summary>
    public static void Open(TerminalLaunch launch, Func<string, string?> environment, Func<string, bool> onPath, Func<bool> scopeWorks,
        Action<string, string[]> start)
    {
        var (file, arguments) = Wrap(launch, environment, onPath);
        if (file != launch.File && scopeWorks())
        {
            start(file, arguments);
            return;
        }

        start(launch.File, launch.Arguments);
    }

    private static readonly Lazy<bool> Probe = new(() =>
    {
        try
        {
            var info = new ProcessStartInfo("systemd-run") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (var argument in new[] { "--user", "--scope", "--quiet", "--collect", "--", "true" })
            {
                info.ArgumentList.Add(argument);
            }

            using var process = Process.Start(info);
            if (process is null)
            {
                return false;
            }

            if (!process.WaitForExit(5000))
            {
                process.Kill();
                return false;
            }

            return process.ExitCode == 0;
        }
        catch (Exception)
        {
            return false;
        }
    });

    /// <summary>Whether systemd-run can create a user scope here (no user bus, for example, means it cannot). Checked once.</summary>
    public static bool ScopeWorks() => Probe.Value;
}
