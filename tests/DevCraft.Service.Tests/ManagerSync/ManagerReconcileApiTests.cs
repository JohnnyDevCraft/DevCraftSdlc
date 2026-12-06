using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using DevCraft.Core.Domain.ManagerSync;
using DevCraft.Core.ManagerSync;

namespace DevCraft.Service.Tests.ManagerSync;

/// <summary>
/// TEST-114 (TASK-105, R25): Reconcile is refused with the reason unless Manager publishes <c>safe-full-sync</c>; with it,
/// the next cycle is asked for a Reconciliation session. That the cycle then sends one is checked in
/// <c>ManagerSyncServiceTests.ReconcileRequestSendsReconciliationSession</c> (Core tests).
/// </summary>
[Collection("Service")]
public class ManagerReconcileApiTests
{
    [Fact]
    public async Task WithoutCapabilityIsRefusedWithTheReason()
    {
        using var factory = new ServiceFactory();
        var client = factory.Authorized();
        Seed(factory, ManagerSyncConnectionStatus.Connected, "[]");

        var response = await client.PostAsync("/api/manager/reconcile", null);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonObject>();
        Assert.False(body!["ok"]!.GetValue<bool>());
        Assert.Equal(ManagerSyncMessages.ReconcileNeedsNewerManager, body["error"]!.GetValue<string>());
        Assert.False(ManagerSyncWakeProbe.Wakeup(factory).TakeReconcile());
        Assert.False(await ManagerSyncWakeProbe.WokenAsync(factory));
    }

    [Fact]
    public async Task NotConnectedIsRefused()
    {
        using var factory = new ServiceFactory();
        var client = factory.Authorized();

        var response = await client.PostAsync("/api/manager/reconcile", null);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonObject>();
        Assert.Equal(ManagerSyncMessages.NotConnected, body!["error"]!.GetValue<string>());
        Assert.False(ManagerSyncWakeProbe.Wakeup(factory).TakeReconcile());
    }

    [Fact]
    public async Task WithCapabilityAsksTheNextCycleForReconciliation()
    {
        using var factory = new ServiceFactory();
        var client = factory.Authorized();
        Seed(factory, ManagerSyncConnectionStatus.Connected, "[\"safe-full-sync\"]");

        var response = await client.PostAsync("/api/manager/reconcile", null);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.True((await response.Content.ReadFromJsonAsync<JsonObject>())!["ok"]!.GetValue<bool>());
        Assert.True(await ManagerSyncWakeProbe.WokenAsync(factory));
        Assert.True(ManagerSyncWakeProbe.Wakeup(factory).TakeReconcile());
    }

    internal static void Seed(ServiceFactory factory, ManagerSyncConnectionStatus status, string capabilities) => factory.WithDb(db =>
    {
        db.ManagerSyncStates.Add(new ManagerSyncState
        {
            Origin = ManagerSyncDefaults.DefaultOrigin,
            ConnectionStatus = status,
            Capabilities = capabilities,
        });
        db.SaveChanges();
        return 0;
    });
}
