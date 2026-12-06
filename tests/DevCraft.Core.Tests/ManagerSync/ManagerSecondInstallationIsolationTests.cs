using DevCraft.Core.ManagerSync;

namespace DevCraft.Core.Tests.ManagerSync;

/// <summary>
/// TEST-116 (R16, A16, acceptance): two installations with separate databases, syncing to the same Manager, never share
/// an installation key, an epoch or a secret entry, and every call each one makes carries its own key.
/// </summary>
public class ManagerSecondInstallationIsolationTests
{
    [Fact]
    public async Task InstallationsKeepTheirOwnKeyEpochAndSecretEntry()
    {
        using var firstDb = new ManagerSyncDb();
        using var secondDb = new ManagerSyncDb();
        firstDb.AddTree("Shop", "https://github.com/o/shop.git", 1);
        secondDb.AddTree("Shop", "https://github.com/o/shop.git", 1);
        var manager = new FakeManagerApi();
        var first = new ManagerSyncCycleHarness(firstDb, manager);
        await first.ConnectAsync();
        await first.RunAsync();
        var firstCalls = manager.Contexts.Count;
        var second = new ManagerSyncCycleHarness(secondDb, manager);
        await second.ConnectAsync();
        await second.RunAsync();

        var firstKey = (await first.Settings.GetAsync()).InstallationKey!.Value;
        var secondKey = (await second.Settings.GetAsync()).InstallationKey!.Value;
        Assert.NotEqual(firstKey, secondKey);

        var firstEpoch = (await first.StateAsync()).Epoch;
        var secondEpoch = (await second.StateAsync()).Epoch;
        Assert.NotNull(firstEpoch);
        Assert.NotEqual(firstEpoch, secondEpoch);
        Assert.NotEqual(ManagerSyncSecretNames.RefreshToken(firstKey), ManagerSyncSecretNames.RefreshToken(secondKey));

        Assert.All(manager.Contexts.Take(firstCalls), c => Assert.Equal(firstKey, c.InstallationKey));
        Assert.All(manager.Contexts.Skip(firstCalls), c => Assert.Equal(secondKey, c.InstallationKey));
        Assert.Equal(2, manager.SessionRequests.Count);
        Assert.Equal(firstEpoch, manager.SessionRequests[0].SourceEpoch);
        Assert.Equal(secondEpoch, manager.SessionRequests[1].SourceEpoch);
    }
}
