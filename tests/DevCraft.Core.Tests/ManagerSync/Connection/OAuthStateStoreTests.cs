using DevCraft.Core.ManagerSync.Connection;

namespace DevCraft.Core.Tests.ManagerSync.Connection;

/// <summary>TEST-071 (TASK-071, R10): a random, single-use state that expires after 10 minutes.</summary>
public class OAuthStateStoreTests
{
    [Fact]
    public void StateIsRandomAndSingleUse()
    {
        var store = new OAuthStateStore(new ManualClock());

        var state = store.Create();

        Assert.True(state.Length >= 43);
        Assert.NotEqual(state, store.Create());
        Assert.True(store.TryConsume(state));
        Assert.False(store.TryConsume(state));
        Assert.False(store.TryConsume("never-issued"));
    }

    [Fact]
    public void StateExpiresAtTenMinutes()
    {
        var clock = new ManualClock();
        var store = new OAuthStateStore(clock);
        var fresh = store.Create();
        var stale = store.Create();

        clock.Advance(TimeSpan.FromMinutes(10) - TimeSpan.FromSeconds(1));
        Assert.True(store.TryConsume(fresh));

        clock.Advance(TimeSpan.FromSeconds(1));
        Assert.False(store.TryConsume(stale));
        Assert.Equal(TimeSpan.FromMinutes(10), OAuthStateStore.Lifetime);
    }
}
