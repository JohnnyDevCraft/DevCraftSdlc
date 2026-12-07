using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using DevCraft.Core.Domain.ManagerSync;
using DevCraft.Core.ManagerSync;

namespace DevCraft.Service.Tests.ManagerSync;

/// <summary>TASK-104, TASK-105: Sync Now, a settings save and a finished Connect wake the sync loop at once.</summary>
[Collection("Service")]
public class ManagerSyncWakeApiTests
{
    [Fact]
    public async Task SyncNowWakesTheLoopWithoutWaiting()
    {
        using var factory = new ServiceFactory();
        var client = factory.Authorized();
        ManagerReconcileApiTests.Seed(factory, ManagerSyncConnectionStatus.Connected, "[]");
        Assert.False(await ManagerSyncWakeProbe.WokenAsync(factory));

        var response = await client.PostAsync("/api/manager/sync", null);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.True((await response.Content.ReadFromJsonAsync<JsonObject>())!["ok"]!.GetValue<bool>());
        Assert.True(await ManagerSyncWakeProbe.WokenAsync(factory));
        Assert.False(ManagerSyncWakeProbe.Wakeup(factory).TakeReconcile());
    }

    /// <summary>Review S5: Sync Now is refused like Reconcile when no cycle would run, instead of answering "ok".</summary>
    [Fact]
    public async Task SyncNowWhenNotConnectedIsRefused()
    {
        using var factory = new ServiceFactory();
        var client = factory.Authorized();

        var response = await client.PostAsync("/api/manager/sync", null);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonObject>();
        Assert.False(body!["ok"]!.GetValue<bool>());
        Assert.Equal(ManagerSyncMessages.NotConnected, body["error"]!.GetValue<string>());
        Assert.False(await ManagerSyncWakeProbe.WokenAsync(factory));
    }

    [Fact]
    public async Task SavingSettingsWakesTheLoop()
    {
        using var factory = new ServiceFactory();
        var client = factory.Authorized();

        (await ManagerSettingsApiTests.Put(client, """{"intervalSeconds":15}""")).EnsureSuccessStatusCode();

        Assert.True(await ManagerSyncWakeProbe.WokenAsync(factory));
    }

    [Fact]
    public async Task InvalidSettingsDoNotWakeTheLoop()
    {
        using var factory = new ServiceFactory();
        var client = factory.Authorized();

        Assert.Equal(HttpStatusCode.BadRequest, (await ManagerSettingsApiTests.Put(client, """{"intervalSeconds":5}""")).StatusCode);

        Assert.False(await ManagerSyncWakeProbe.WokenAsync(factory));
    }

    [Fact]
    public async Task FinishedConnectWakesTheLoop()
    {
        using var factory = new ManagerConnectServiceFactory();
        var client = factory.Authorized();
        var connect = await client.PostAsync("/api/manager/connect", null);
        var authorizeUrl = new Uri((await connect.Content.ReadFromJsonAsync<JsonObject>())!["authorizeUrl"]!.GetValue<string>());
        var state = ManagerConnectApiTests.Query(authorizeUrl)["state"];
        Assert.False(await ManagerSyncWakeProbe.WokenAsync(factory));

        await factory.Listener.DeliverAsync(state, FakeManagerServer.Code);

        Assert.True(await ManagerSyncWakeProbe.WokenAsync(factory));
    }
}
