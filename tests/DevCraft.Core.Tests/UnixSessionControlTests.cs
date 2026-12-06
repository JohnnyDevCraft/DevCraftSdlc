using System.Diagnostics;
using DevCraft.Core.Automation;

namespace DevCraft.Core.Tests;

/// <summary>The Unix sweep (Spec R5.2, R5.3): only owned processes, one by one, graceful then forced.</summary>
public class UnixSessionControlTests
{
    private static readonly DateTime Started = new(2026, 12, 5, 10, 0, 0, DateTimeKind.Utc);

    private sealed class World : IDisposable
    {
        public World()
        {
            Table.Add(10, 1, 10, Started.AddHours(-1));                         // gnome-terminal-server
            Table.Add(500, 10, 500, Started);                                    // run A's script (leader)
            Table.Add(501, 500, 500, Started.AddSeconds(1));                     // run A's agent
            Table.Add(502, 1, 500, Started.AddSeconds(2), token: A.ToString());  // run A's helper, reparented
            Table.Add(600, 10, 600, Started);                                    // run B's script
            Table.Add(601, 600, 600, Started.AddSeconds(1));                     // run B's agent
            Table.Add(503, 1, 999, Started);                                     // unrelated, nearby PID
            Sessions = new UnixSessionControl(Directory.Path, Table, TimeSpan.FromSeconds(2), log: Log, sleep: _ => { });
        }

        public static readonly Guid A = Guid.NewGuid();
        public static readonly Guid B = Guid.NewGuid();
        public TestDirectory Directory { get; } = new();
        public FakeProcessTable Table { get; } = new();
        public RecordingServiceLog Log { get; } = new();
        public UnixSessionControl Sessions { get; }
        public SessionIdentity RunA { get; } = new(A, 500, Started, 500, "gnome-terminal", null);

        public void Dispose() => Directory.Dispose();
    }

    [Fact]
    public void RequestStop_SignalsMembersNotLeader_AndNothingElse()
    {
        using var w = new World();

        w.Sessions.RequestStop(w.RunA);

        Assert.Equal([501, 502], w.Table.SignalledWith(UnixSignals.Terminate).Order());
        Assert.Empty(w.Table.SignalledWith(UnixSignals.Kill));
        Assert.True(File.Exists(SessionMarkers.For(w.Directory.Path, World.A).Stop));
    }

    [Fact]
    public void ForceStop_KillsSurvivors_ThenLeader()
    {
        using var w = new World();
        w.Table.IgnoreTerm.Add(500);

        w.Sessions.ForceStop(w.RunA);

        Assert.Equal([501, 502], w.Table.SignalledWith(UnixSignals.Kill).Where(p => p != 500).Order());
        Assert.Contains(500, w.Table.SignalledWith(UnixSignals.Terminate));
        Assert.Contains(500, w.Table.SignalledWith(UnixSignals.Kill));
        Assert.DoesNotContain(w.Table.Signals, s => s.Pid is 10 or 600 or 601 or 503);
    }

    [Fact]
    public void ForceStop_UnverifiedLeader_IsNeverSignalled()
    {
        using var w = new World();
        w.Table.Processes.Remove(500);
        w.Table.Add(500, 1, 500, Started.AddMinutes(10));

        w.Sessions.ForceStop(w.RunA);

        Assert.DoesNotContain(w.Table.Signals, s => s.Pid == 500);
        Assert.Equal([502], w.Table.SignalledWith(UnixSignals.Kill));
    }

    [Fact]
    public void StopMembers_NeverSignalsTheLeader()
    {
        using var w = new World();
        w.Table.IgnoreTerm.Add(502);

        w.Sessions.StopMembers(w.RunA);

        Assert.DoesNotContain(w.Table.Signals, s => s.Pid == 500);
        Assert.Contains(502, w.Table.SignalledWith(UnixSignals.Kill));
        Assert.Contains(500, w.Table.Processes.Keys);
    }

    [Fact]
    public void RefusedSignal_IsLogged_AndNotEscalated()
    {
        using var w = new World();
        w.Table.Refuse.Add(501);

        w.Sessions.RequestStop(w.RunA);

        Assert.Contains(w.Log.Entries, e => e.Message.Contains("process 501"));
        Assert.DoesNotContain((501, UnixSignals.Kill), w.Table.Signals);
    }

    private sealed class RecordingCloser : IWindowCloser
    {
        public List<SessionIdentity> Closed { get; } = [];

        public void Close(SessionIdentity identity) => Closed.Add(identity);
    }

    private static (UnixSessionControl Sessions, RecordingCloser Closer, SessionIdentity Identity) MacRun(World w)
    {
        var closer = new RecordingCloser();
        var sessions = new UnixSessionControl(w.Directory.Path, w.Table, TimeSpan.FromSeconds(2), log: w.Log, sleep: _ => { }, windowCloser: closer);
        return (sessions, closer, w.RunA with { TerminalId = "terminal", WindowHandle = "/dev/ttys004" });
    }

    [Fact]
    public void CloseWindow_LeaderGoneAndNeverSeen_DoesNotCloseByTty()
    {
        // Security review (round 2) #1: after a restart the run's window may be long gone and macOS may have handed its
        // tty to one of the operator's own windows. A tty this service never saw the run hold is not closed.
        using var w = new World();
        var (sessions, closer, identity) = MacRun(w);
        w.Table.Processes.Remove(500);

        sessions.CloseWindow(identity);

        Assert.Empty(closer.Closed);
        Assert.Contains(w.Log.Entries, e => e.Message.Contains("not closing", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void CloseWindow_LeaderAlive_ClosesItsWindow()
    {
        using var w = new World();
        var (sessions, closer, identity) = MacRun(w);

        sessions.CloseWindow(identity);

        Assert.Equal([identity], closer.Closed);
    }

    [Fact]
    public void CloseWindow_AfterTheStopSawTheLeader_ClosesEvenOnceTheScriptExited()
    {
        using var w = new World();
        var (sessions, closer, identity) = MacRun(w);
        w.Table.IgnoreTerm.Add(500);

        sessions.ForceStop(identity);
        Assert.DoesNotContain(500, w.Table.Processes.Keys);
        sessions.CloseWindow(identity);

        Assert.Equal([identity], closer.Closed);
    }

    [Fact]
    public void CloseWindow_IsOneShot_PerRun()
    {
        using var w = new World();
        var (sessions, closer, identity) = MacRun(w);
        sessions.RequestStop(identity);
        w.Table.Processes.Remove(500);

        sessions.CloseWindow(identity);
        sessions.CloseWindow(identity);

        Assert.Single(closer.Closed);
    }

    [Theory]
    [InlineData("/dev/ttys004", true)]
    [InlineData("/dev/tty12", true)]
    [InlineData(" /dev/ttys004\n", false)]
    [InlineData("/dev/ttys004\" then quit", false)]
    [InlineData("/dev/pts/3", false)]
    [InlineData("", false)]
    public void MacWindowCloser_AcceptsOnlyATtyPath(string handle, bool valid)
    {
        Assert.Equal(valid, MacWindowCloser.IsTty(handle));
    }

    [Fact]
    public void MacWindowCloser_RejectsABadHandle_BeforeRunningAnyScript()
    {
        var identity = new SessionIdentity(Guid.NewGuid(), 1, null, null, "terminal", "/dev/ttys1\" then quit");

        var error = Assert.Throws<InvalidOperationException>(() => new MacWindowCloser().Close(identity));

        Assert.Contains("not a tty", error.Message);
    }

    [Fact]
    public void LegacyScript_IsRecognisedByItsCommandLine()
    {
        using var w = new World();
        w.Table.CommandLines[500] = $"/bin/sh /home/me/.DevCraft/data/runs/{World.A:N}.sh";
        w.Table.CommandLines[600] = "/bin/sh /home/me/other.sh";

        Assert.True(w.Sessions.IsLegacyScriptAlive(World.A, 500));
        Assert.False(w.Sessions.IsLegacyScriptAlive(World.B, 600));
        Assert.False(w.Sessions.IsLegacyScriptAlive(World.A, 4444));
    }
}

/// <summary>The sweep against real processes (Linux only): a real session ends, another session survives.</summary>
public class UnixSessionControlNativeTests
{
    [Fact]
    public void Sweep_EndsRealSession()
    {
        if (!OperatingSystem.IsLinux() || !File.Exists("/usr/bin/setsid"))
        {
            return;
        }

        using var directory = new TestDirectory();
        var runId = Guid.NewGuid();
        Process? run = null;
        Process? other = null;
        try
        {
            // The run: a session leader with a background child that ignores SIGTERM and carries the run token.
            var script = directory.File("run.sh");
            File.WriteAllText(script, $"#!/bin/sh\nDEVCRAFT_RUN_ID={runId}\nexport DEVCRAFT_RUN_ID\n(trap '' TERM; while :; do sleep 1; done) &\nwait\n");
            run = Process.Start(new ProcessStartInfo("/usr/bin/setsid", ["/bin/sh", script]) { UseShellExecute = false })!;
            other = Process.Start(new ProcessStartInfo("/usr/bin/setsid", ["/bin/sh", "-c", "sleep 60"]) { UseShellExecute = false })!;
            var table = new LinuxProcessTable();
            var leader = WaitForSessionLeader(table, run.Id);
            var identity = new SessionIdentity(runId, leader.Pid, leader.StartedAt, leader.SessionId, "gnome-terminal", null);
            var sessions = new UnixSessionControl(directory.Path, table, TimeSpan.FromSeconds(1));
            Assert.NotEmpty(sessions.Members(identity));

            sessions.RequestStop(identity);
            Thread.Sleep(1000);
            sessions.ForceStop(identity);
            run.WaitForExit(5000);

            var deadline = DateTime.UtcNow.AddSeconds(5);
            while (DateTime.UtcNow < deadline && table.List().Any(p => p.SessionId == identity.SessionId))
            {
                Thread.Sleep(100);
            }

            Assert.DoesNotContain(table.List(), p => p.SessionId == identity.SessionId);
            Assert.False(other.HasExited);
        }
        finally
        {
            foreach (var process in new[] { run, other })
            {
                try
                {
                    if (process is { HasExited: false })
                    {
                        process.Kill(entireProcessTree: true);
                    }
                }
                catch (InvalidOperationException)
                {
                }

                process?.Dispose();
            }
        }
    }

    private static ProcessEntry WaitForSessionLeader(IProcessTable table, int pid)
    {
        // setsid forks when it is a process group leader; the shell is then setsid's child.
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (DateTime.UtcNow < deadline)
        {
            var leader = table.List().FirstOrDefault(p => (p.Pid == pid || p.ParentPid == pid) && p.SessionId == p.Pid);
            if (leader is not null)
            {
                return leader;
            }

            Thread.Sleep(50);
        }

        throw new InvalidOperationException("The test session did not start.");
    }
}
