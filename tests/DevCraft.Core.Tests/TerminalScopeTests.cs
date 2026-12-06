using DevCraft.Core.Automation;

namespace DevCraft.Core.Tests;

/// <summary>
/// On Linux under systemd, the terminal starts in its own transient scope (beta.13 smoke, Issues I10). Otherwise a
/// terminal application that the service starts as its first instance (Ptyxis does this when none is running) sits in
/// the service's cgroup, and systemd kills it when the service stops: that closes AI Assistance windows and any window
/// the operator opened in that instance (Spec R5.6, R6.1).
/// </summary>
public class TerminalScopeTests
{
    private static readonly TerminalLaunch Ptyxis = new("ptyxis", ["--new-window", "--", "/bin/sh", "/tmp/run.sh"], Id: "ptyxis");

    private static Func<string, string?> Env(string? invocationId) => name => name == "INVOCATION_ID" ? invocationId : null;

    [Fact]
    public void UnderSystemd_StartsTheTerminalInItsOwnScope()
    {
        var (file, arguments) = TerminalScope.Wrap(Ptyxis, Env("4f1c"), name => name == "systemd-run");

        Assert.Equal("systemd-run", file);
        Assert.Equal(["--user", "--scope", "--quiet", "--collect", "--", "ptyxis", "--new-window", "--", "/bin/sh", "/tmp/run.sh"], arguments);
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData("4f1c", false)]
    public void NotUnderSystemdOrWithoutSystemdRun_StartsTheTerminalAsIs(string? invocationId, bool hasSystemdRun)
    {
        var (file, arguments) = TerminalScope.Wrap(Ptyxis, Env(invocationId), _ => hasSystemdRun);

        Assert.Equal("ptyxis", file);
        Assert.Equal(Ptyxis.Arguments, arguments);
    }
}
