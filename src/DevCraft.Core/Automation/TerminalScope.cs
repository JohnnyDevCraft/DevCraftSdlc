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

    private static readonly ScopeProbe Probe = new(ProbeOnce, () => DateTime.UtcNow, message => Console.Error.WriteLine(message));

    private static bool ProbeOnce()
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
    }

    /// <summary>Whether systemd-run can create a user scope here (no user bus, for example, means it cannot); see <see cref="ScopeProbe"/>.</summary>
    public static bool ScopeWorks() => Probe.Works();
}

/// <summary>
/// Remembers whether systemd-run can create a user scope (code review round 2, nit 3). A success is kept for the life of
/// the service; a failure only for <see cref="RetryAfter"/>, because a service that started before the user bus was
/// ready would otherwise open every window without a scope until it restarted. The first fallback is logged once.
/// </summary>
public sealed class ScopeProbe(Func<bool> probe, Func<DateTime> now, Action<string>? log = null)
{
    public static readonly TimeSpan RetryAfter = TimeSpan.FromMinutes(2);

    private readonly object _gate = new();
    private bool _works;
    private DateTime? _failedAt;
    private bool _logged;

    public bool Works()
    {
        lock (_gate)
        {
            if (_works)
            {
                return true;
            }

            if (_failedAt is { } failed && now() - failed < RetryAfter)
            {
                return false;
            }

            _works = probe();
            if (_works)
            {
                return true;
            }

            _failedAt = now();
            if (!_logged)
            {
                _logged = true;
                log?.Invoke($"systemd-run could not create a user scope; terminals open without a scope (they stop with the service) until a check {RetryAfter.TotalMinutes:0} minutes from now succeeds.");
            }

            return false;
        }
    }
}
