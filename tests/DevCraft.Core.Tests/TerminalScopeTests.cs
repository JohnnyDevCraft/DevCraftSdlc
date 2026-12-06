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

    [Fact]
    public void ScopedStartFails_AfterTheWindowOpened_DoesNotOpenASecondWindow()
    {
        var started = new List<string>();

        var error = Assert.Throws<InvalidOperationException>(() => TerminalScope.Open(Ptyxis, Env("4f1c"), _ => true, () => true,
            (file, _) =>
            {
                started.Add(file);
                throw new InvalidOperationException("ptyxis exited 1 within 10 s.");
            }));

        Assert.Equal(["systemd-run"], started);
        Assert.Contains("exited 1", error.Message);
    }

    [Fact]
    public void SystemdRunCannotCreateAScope_OpensTheTerminalAsIs_Once()
    {
        var started = new List<string>();

        TerminalScope.Open(Ptyxis, Env("4f1c"), _ => true, () => false, (file, _) => started.Add(file));

        Assert.Equal(["ptyxis"], started);
    }

    [Fact]
    public void NotUnderSystemd_NeverProbes()
    {
        var started = new List<string>();

        TerminalScope.Open(Ptyxis, Env(null), _ => true, () => throw new InvalidOperationException("probed"), (file, _) => started.Add(file));

        Assert.Equal(["ptyxis"], started);
    }

    // Code review (round 2) nit 3: a probe that failed because the user bus was not ready yet must not disable scopes
    // until the next restart.
    [Fact]
    public void Probe_CachesASuccess()
    {
        var calls = 0;
        var now = new DateTime(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc);
        var probe = new ScopeProbe(() => { calls++; return true; }, () => now);

        Assert.True(probe.Works());
        now = now.AddHours(5);
        Assert.True(probe.Works());

        Assert.Equal(1, calls);
    }

    [Fact]
    public void Probe_RetriesAFailure_AfterTheRetryInterval_AndLogsTheFallbackOnce()
    {
        var results = new Queue<bool>([false, false, true]);
        var calls = 0;
        var logged = new List<string>();
        var now = new DateTime(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc);
        var probe = new ScopeProbe(() => { calls++; return results.Dequeue(); }, () => now, logged.Add);

        Assert.False(probe.Works());
        now += ScopeProbe.RetryAfter - TimeSpan.FromSeconds(1);
        Assert.False(probe.Works());
        Assert.Equal(1, calls);

        now += TimeSpan.FromSeconds(2);
        Assert.False(probe.Works());
        Assert.Equal(2, calls);

        now += ScopeProbe.RetryAfter;
        Assert.True(probe.Works());
        Assert.Equal(3, calls);
        Assert.Single(logged);
        Assert.Contains("without a scope", logged[0]);
    }
}
