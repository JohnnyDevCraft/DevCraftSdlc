using DevCraft.Core.Automation;

namespace DevCraft.Core.Tests;

/// <summary>Liveness of a tracked session comes from its identity only (TASK-048): never from a bare PID.</summary>
public class ShellAgentLauncherTests
{
    private static readonly DateTime Started = new(2026, 12, 5, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void IsAlive_ReusedPid_IsNotAlive()
    {
        using var directory = new TestDirectory();
        var table = new FakeProcessTable();
        var identity = new SessionIdentity(Guid.NewGuid(), 4242, Started, 4242, "gnome-terminal", null);
        // A fresh session control (as after a restart) and an unrelated process now holding PID 4242.
        table.Add(4242, 1, 4242, Started.AddMinutes(30));
        var sessions = new UnixSessionControl(directory.Path, table, TimeSpan.FromSeconds(1), sleep: _ => { });

        Assert.False(sessions.IsAlive(identity));
    }

    [Fact]
    public void IsAlive_MatchingIdentity_IsAlive_UntilTheExitMarker()
    {
        using var directory = new TestDirectory();
        var table = new FakeProcessTable();
        var identity = new SessionIdentity(Guid.NewGuid(), 4242, Started, 4242, "gnome-terminal", null);
        table.Add(4242, 1, 4242, Started.AddMilliseconds(400));
        var sessions = new UnixSessionControl(directory.Path, table, TimeSpan.FromSeconds(1), sleep: _ => { });

        Assert.True(sessions.IsAlive(identity));
        File.WriteAllText(SessionMarkers.For(directory.Path, identity.RunId).Exit, "0");
        Assert.False(sessions.IsAlive(identity));
        Assert.True(sessions.ExitRecorded(identity));
    }
}
