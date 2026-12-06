using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using DevCraft.Core.Domain.ManagerSync;
using DevCraft.Core.ManagerSync;
using DevCraft.Core.ManagerSync.Connection;
using Microsoft.Extensions.DependencyInjection;

namespace DevCraft.Service.Tests.ManagerSync;

/// <summary>TEST-079 (TASK-075, R14): Disconnect tells Manager when it can, and always deletes the local tokens and keeps local data.</summary>
[Collection("Service")]
public class ManagerDisconnectTests
{
    [Fact]
    public async Task DeletesTokensEvenWhenManagerDown()
    {
        using var factory = new ManagerConnectServiceFactory();
        var client = factory.Authorized();
        var key = await ConnectedAsync(factory, client);
        var before = Counts(factory);
        factory.Manager.Down = true;

        var response = await client.DeleteAsync("/api/manager/connection");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = (await response.Content.ReadFromJsonAsync<JsonObject>())!;
        Assert.True(body["ok"]!.GetValue<bool>());
        Assert.False(body["managerNotified"]!.GetValue<bool>());
        Assert.False(string.IsNullOrWhiteSpace(body["warning"]!.GetValue<string>()));
        Assert.Null(factory.Secrets.Get(ManagerSyncSecretNames.RefreshToken(key)));
        Assert.Equal("NotConnected", await ManagerConnectApiTests.Status(client));
        Assert.Equal(before, Counts(factory));
        Assert.Contains(factory.Manager.Requests, r => r.Path == "/api/v1/installations/disconnect");

        // The in-memory access token is gone too.
        var tokens = factory.Services.GetRequiredService<IManagerAccessTokenProvider>();
        var error = await Assert.ThrowsAsync<ManagerSyncTokenException>(() => tokens.GetAccessTokenAsync(CancellationToken.None));
        Assert.Equal(DevCraft.Core.ManagerSync.Api.ManagerSyncErrorKind.ReconnectRequired, error.Kind);
    }

    [Fact]
    public async Task TellsManagerWhenItIsUp()
    {
        using var factory = new ManagerConnectServiceFactory();
        var client = factory.Authorized();
        var key = await ConnectedAsync(factory, client);
        var settingsBefore = await client.GetStringAsync("/api/manager/settings");

        var body = await (await client.DeleteAsync("/api/manager/connection")).Content.ReadFromJsonAsync<JsonObject>();

        Assert.True(body!["managerNotified"]!.GetValue<bool>());
        var disconnect = factory.Manager.Requests.Single(r => r.Path == "/api/v1/installations/disconnect");
        Assert.Equal("Bearer " + FakeManagerServer.AccessToken(1), disconnect.Authorization);
        Assert.Null(factory.Secrets.Get(ManagerSyncSecretNames.RefreshToken(key)));
        Assert.Equal(settingsBefore, await client.GetStringAsync("/api/manager/settings"));
    }

    [Fact]
    public async Task ManagerUnreachableAfterRestartStillDeletesTheToken()
    {
        using var factory = new ManagerConnectServiceFactory();
        var client = factory.Authorized();
        var settings = await client.GetFromJsonAsync<JsonObject>("/api/manager/settings");
        var key = settings!["installationKey"]!.GetValue<Guid>();
        factory.Secrets.Set(ManagerSyncSecretNames.RefreshToken(key), "stored-refresh-token");
        factory.WithDb(db =>
        {
            db.ManagerSyncStates.Add(new ManagerSyncState { Origin = ManagerSyncDefaults.DefaultOrigin, ConnectionStatus = ManagerSyncConnectionStatus.Connected, DiscoveredClientId = FakeManagerServer.ClientId });
            return db.SaveChanges();
        });
        factory.Manager.Down = true;

        var response = await client.DeleteAsync("/api/manager/connection");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty(factory.Secrets.Values);
        Assert.Equal("NotConnected", await ManagerConnectApiTests.Status(client));
    }

    [Fact]
    public async Task CancellingDisconnectStillDeletesTheTokenAndDisconnects()
    {
        // S1 (R14): the operator closes the tab or presses Ctrl+C while Manager is slow to answer.
        using var factory = new ManagerConnectServiceFactory();
        var client = factory.Authorized();
        var key = await ConnectedAsync(factory, client);
        factory.Manager.HoldDisconnect = new TaskCompletionSource();
        var connection = factory.Services.GetRequiredService<ManagerConnectionService>();
        using var aborted = new CancellationTokenSource();

        var disconnect = connection.DisconnectAsync(aborted.Token);
        await EventuallyAsync(() => factory.Manager.Requests.Any(r => r.Path == "/api/v1/installations/disconnect"));
        await aborted.CancelAsync();
        factory.Manager.HoldDisconnect.TrySetResult();
        await disconnect;

        Assert.Null(factory.Secrets.Get(ManagerSyncSecretNames.RefreshToken(key)));
        Assert.Equal("NotConnected", await ManagerConnectApiTests.Status(client));
    }

    internal static async Task<Guid> ConnectedAsync(ManagerConnectServiceFactory factory, HttpClient client)
    {
        var query = ManagerConnectApiTests.Query(await ManagerConnectApiTests.ConnectAsync(client));
        Assert.Equal(ManagerCallbackReply.Completed, await factory.Listener.DeliverAsync(query["state"], FakeManagerServer.Code));
        var status = await client.GetFromJsonAsync<JsonObject>("/api/manager/status");
        Assert.Equal("Connected", status!["status"]!.GetValue<string>());
        return status["installationKey"]!.GetValue<Guid>();
    }

    private static async Task EventuallyAsync(Func<bool> condition)
    {
        for (var attempt = 0; attempt < 200 && !condition(); attempt++)
        {
            await Task.Delay(25);
        }

        Assert.True(condition());
    }

    private static string Counts(ServiceFactory factory) => factory.WithDb(db =>
        $"projects={db.Projects.Count()} features={db.Features.Count()} workitems={db.WorkItems.Count()} logs={db.FeatureLogs.Count()} skills={db.Skills.Count()} agents={db.AgentSystems.Count()} settings={db.ManagerSyncSettings.Count()}");
}
