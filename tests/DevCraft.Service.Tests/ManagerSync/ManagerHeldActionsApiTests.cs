using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using DevCraft.Core.Domain.ManagerSync;
using DevCraft.Core.ManagerSync;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Service.Tests.ManagerSync;

/// <summary>
/// TEST-062 (WI-151 TASK-057, R10, R11): retry and resend change exactly what they report and wake the loop; resend
/// candidates are listed only when Manager offers its inventory. All three sit under <c>/api/manager</c> (ask first).
/// </summary>
[Collection("Service")]
public class ManagerHeldActionsApiTests
{
    [Fact]
    public async Task RetryClearsHoldsAndReturnsTheCount()
    {
        using var factory = new ServiceFactory();
        var client = factory.Authorized();
        var held = Seed(factory, held: true);
        Seed(factory, held: true, excluded: true);

        var response = await client.PostAsJsonAsync("/api/manager/held/retry", new { scope = "All" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonObject>();
        Assert.True(body!["ok"]!.GetValue<bool>());
        Assert.Equal(1, body["changed"]!.GetValue<int>());
        Assert.Null(Row(factory, held).HeldReason);
        Assert.True(await ManagerSyncWakeProbe.WokenAsync(factory));
    }

    [Fact]
    public async Task RetryOfOneRecordNeedsTheRecord()
    {
        using var factory = new ServiceFactory();
        var client = factory.Authorized();
        var held = Seed(factory, held: true);

        var refused = await client.PostAsJsonAsync("/api/manager/held/retry", new { scope = "Record" });
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.NotNull(Row(factory, held).HeldReason);

        var response = await client.PostAsJsonAsync("/api/manager/held/retry", new { scope = "Record", entityType = "Projects", sourceId = held });
        Assert.Equal(1, (await response.Content.ReadFromJsonAsync<JsonObject>())!["changed"]!.GetValue<int>());
    }

    [Fact]
    public async Task ResendGivesAcknowledgedRecordsANewRevision()
    {
        using var factory = new ServiceFactory();
        var client = factory.Authorized();
        var acked = Seed(factory, held: false);
        var before = Row(factory, acked).Revision;

        var response = await client.PostAsJsonAsync("/api/manager/resend", new { entityType = "Projects" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(1, (await response.Content.ReadFromJsonAsync<JsonObject>())!["changed"]!.GetValue<int>());
        Assert.True(Row(factory, acked).Revision > before);
    }

    [Fact]
    public async Task ResendWithoutASelectionIsRefused()
    {
        using var factory = new ServiceFactory();
        var client = factory.Authorized();

        var response = await client.PostAsJsonAsync("/api/manager/resend", new { });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task CandidatesNeedAConnectedManagerWithInventory()
    {
        using var factory = new ServiceFactory();
        var client = factory.Authorized();
        ManagerReconcileApiTests.Seed(factory, ManagerSyncConnectionStatus.Connected, "[]");

        var body = await client.GetFromJsonAsync<JsonObject>("/api/manager/resend-candidates");

        Assert.False(body!["available"]!.GetValue<bool>());
        Assert.Equal(ManagerInventoryReader.NotOffered, body["reason"]!.GetValue<string>());
        Assert.Empty(body["candidates"]!.AsArray());
    }

    [Fact]
    public async Task CandidatesWhenNotConnectedSayWhy()
    {
        using var factory = new ServiceFactory();
        var client = factory.Authorized();

        var body = await client.GetFromJsonAsync<JsonObject>("/api/manager/resend-candidates");

        Assert.False(body!["available"]!.GetValue<bool>());
        Assert.Equal(ManagerSyncMessages.NotConnected, body["reason"]!.GetValue<string>());
    }

    private static Guid Seed(ServiceFactory factory, bool held, bool excluded = false) => factory.WithDb(db =>
    {
        var id = Guid.NewGuid();
        if (!db.ManagerSyncStates.Any())
        {
            db.ManagerSyncStates.Add(new ManagerSyncState { RevisionCounter = 10 });
        }

        db.ManagerSyncRecords.Add(new ManagerSyncRecord
        {
            EntityType = ManagerSyncEntityType.Projects,
            SourceId = id,
            DtoHash = "hash",
            Revision = 5,
            AcknowledgedRevision = held ? null : 5,
            HeldReason = held ? "Manager rejected this project: invalid." : null,
            HoldKind = held ? ManagerHoldKind.Rejected : ManagerHoldKind.None,
            HoldAttempts = held ? ManagerHoldRetryPolicy.MaxAttempts : 0,
            Excluded = excluded,
        });
        db.SaveChanges();
        return id;
    });

    private static ManagerSyncRecord Row(ServiceFactory factory, Guid id) =>
        factory.WithDb(db => db.ManagerSyncRecords.AsNoTracking().Single(r => r.SourceId == id));
}
