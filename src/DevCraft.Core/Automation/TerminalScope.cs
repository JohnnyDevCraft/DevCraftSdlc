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
}
