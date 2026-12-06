using DevCraft.Core.ManagerSync.Connection;
using Microsoft.Extensions.DependencyInjection;

namespace DevCraft.Service.Tests.ManagerSync;

/// <summary>Review S4 (R10): a listener that fails to start in any way leaves the previous connection exactly as it was.</summary>
[Collection("Service")]
public class ManagerConnectStartFailureTests
{
    [Fact]
    public async Task UnexpectedListenerFailureRestoresThePreviousStatus()
    {
        using var factory = new ManagerConnectServiceFactory();
        var client = factory.Authorized();
        await ManagerDisconnectTests.ConnectedAsync(factory, client);
        factory.Listener.StartFailure = new InvalidOperationException("Kestrel failed to start.");
        var connection = factory.Services.GetRequiredService<ManagerConnectionService>();

        var result = await connection.ConnectAsync();

        Assert.False(result.Ok);
        Assert.False(string.IsNullOrWhiteSpace(result.Error));
        Assert.Equal("Connected", await ManagerConnectApiTests.Status(client));
    }
}
