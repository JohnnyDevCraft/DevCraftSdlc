using DevCraft.Core.ManagerSync;

namespace DevCraft.Service.Tests.ManagerSync;

/// <summary>Review N4 (A5): Connect stores the validated token URL, so refreshes after a restart need no discovery.</summary>
[Collection("Service")]
public class ManagerConnectTokenUrlTests
{
    [Fact]
    public async Task ConnectStoresTheDiscoveredTokenUrl()
    {
        using var factory = new ManagerConnectServiceFactory();
        var client = factory.Authorized();

        await ManagerDisconnectTests.ConnectedAsync(factory, client);

        Assert.Equal(ManagerSyncDefaults.DefaultOrigin + "/oauth/token", factory.WithDb(db => db.ManagerSyncStates.Single().TokenUrl));
    }
}
