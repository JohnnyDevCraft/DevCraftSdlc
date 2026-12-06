using DevCraft.Core.Automation;

namespace DevCraft.Core.Tests;

/// <summary>The one ownership rule (Spec R5.2, Analysis A7), against a fake process table.</summary>
public class SessionOwnershipTests
{
    private static readonly DateTime Started = new(2026, 12, 5, 10, 0, 0, DateTimeKind.Utc);
    private static readonly Guid Run = Guid.NewGuid();

    private static SessionIdentity Leading(int leader = 500) => new(Run, leader, Started, leader, "gnome-terminal", null);

    private static bool Owns(FakeProcessTable table, SessionIdentity identity, int pid) =>
        SessionOwnership.Owned(identity, table).Any(p => p.Pid == pid);

    [Fact]
    public void Owned_WhenSessionMatches_AndLeaderVerified()
    {
        var table = new FakeProcessTable();
        table.Add(500, 10, 500, Started);
        table.Add(501, 500, 500, Started.AddSeconds(2));

        Assert.True(Owns(table, Leading(), 500));
        Assert.True(Owns(table, Leading(), 501));
    }

    [Fact]
    public void Owned_WhenLeaderGone_OnlyByToken()
    {
        var table = new FakeProcessTable();
        table.Add(501, 1, 500, Started.AddSeconds(2), token: Run.ToString());
        table.Add(502, 1, 500, Started.AddSeconds(3));

        Assert.True(Owns(table, Leading(), 501));
        Assert.False(Owns(table, Leading(), 502));
    }

    [Fact]
    public void NotOwned_WhenLeaderPidReused_WithoutToken()
    {
        var table = new FakeProcessTable();
        table.Add(500, 10, 500, Started.AddMinutes(5));
        table.Add(501, 500, 500, Started.AddMinutes(5));

        Assert.Empty(SessionOwnership.Owned(Leading(), table));
    }

    [Fact]
    public void NotOwned_ForAnotherSession_EvenWithTheSamePid()
    {
        var table = new FakeProcessTable();
        table.Add(500, 10, 777, Started);

        Assert.Empty(SessionOwnership.Owned(Leading(), table));
    }

    [Theory]
    [InlineData(500, true)]
    [InlineData(5000, false)]
    public void StartTimes_MatchWithinOneSecond(int offsetMs, bool owned)
    {
        var table = new FakeProcessTable();
        table.Add(500, 10, 500, Started.AddMilliseconds(offsetMs));

        Assert.Equal(owned, Owns(table, Leading(), 500));
    }

    [Fact]
    public void NoIdentity_OwnsNothing()
    {
        var table = new FakeProcessTable();
        table.Add(500, 10, 500, Started);

        Assert.Empty(SessionOwnership.Owned(new SessionIdentity(Run, 500, Started, null, null, null), table));
        Assert.Null(DevCraft.Core.Automation.RunSessions.IdentityOf(new DevCraft.Core.Domain.AgentRun { ProcessId = 500 }));
    }

    /// <summary>A macOS .command script runs under login and the user's shell: it does not lead its session.</summary>
    [Fact]
    public void NonLeaderScript_SessionMatesWithoutToken_AreNotOwned()
    {
        var table = new FakeProcessTable();
        table.Add(400, 1, 400, Started.AddSeconds(-1));              // login (session leader)
        table.Add(450, 400, 400, Started.AddSeconds(-1));            // the user's login shell
        table.Add(500, 450, 400, Started, token: Run.ToString());    // the DevCraft script
        table.Add(501, 500, 400, Started.AddSeconds(1), token: Run.ToString());
        var identity = new SessionIdentity(Run, 500, Started, 400, "terminal", "/dev/ttys004");

        var owned = SessionOwnership.Owned(identity, table).Select(p => p.Pid).ToList();

        Assert.Equal([500, 501], owned.Order());
    }

    [Fact]
    public void Ancestors_AndOtherUsers_AreNeverOwned()
    {
        var table = new FakeProcessTable();
        table.Add(490, 1, 500, Started.AddSeconds(-1), token: Run.ToString());
        table.Add(500, 490, 500, Started);
        table.Add(502, 500, 500, Started.AddSeconds(1), uid: 0);

        var owned = SessionOwnership.Owned(Leading(), table).Select(p => p.Pid).ToList();

        Assert.Equal([500], owned);
    }
}
