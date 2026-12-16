using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using DevCraft.Core.Automation;
using DevCraft.Core.Domain;
using DevCraft.Core.Domain.ManagerSync;
using DevCraft.Core.ManagerSync;

namespace DevCraft.Service.Tests.ManagerSync;

/// <summary>
/// TEST-105 (WI-151 TASK-101, TASK-104): the held list and completeness endpoints keep their JSON shapes, read stored values
/// only, page with a cursor and refuse a bad one; the status view still lists at most 50 held records for older clients and
/// adds the cycle outcome. Both reads need no approval in the API reference.
/// </summary>
[Collection("Service")]
public sealed class ManagerDiagnosticsApiTests
{
    [Fact]
    public async Task HeldAndCompletenessEndpointsContract()
    {
        using var factory = new OutboundRecordingServiceFactory();
        var client = factory.Authorized();
        var project = Seed(factory);

        var page = (await client.GetFromJsonAsync<JsonObject>("/api/manager/held?pageSize=50"))!;
        Assert.Equal(["items", "nextCursor", "total"], page.Select(p => p.Key).Order());
        Assert.Equal(ManagerSyncDefaults.HeldRecordListLimit + 11, page["total"]!.GetValue<int>());
        var first = page["items"]!.AsArray()[0]!.AsObject();
        Assert.Equal(
            ["displayName", "entityType", "holdAttempts", "holdKind", "nextAttemptAt", "projectId", "projectName", "reason", "sourceId"],
            first.Select(p => p.Key).Order());
        Assert.Equal("Projects", first["entityType"]!.GetValue<string>());
        Assert.Equal("Validator", first["holdKind"]!.GetValue<string>());
        Assert.Equal("Local", first["projectName"]!.GetValue<string>());

        var cursor = page["nextCursor"]!.GetValue<string>();
        var second = (await client.GetFromJsonAsync<JsonObject>($"/api/manager/held?pageSize=50&cursor={Uri.EscapeDataString(cursor)}"))!;
        Assert.Equal(11, second["items"]!.AsArray().Count);
        Assert.Null(second["nextCursor"]);

        var filtered = (await client.GetFromJsonAsync<JsonObject>($"/api/manager/held?type=Projects&projectId={project}&kind=Validator&text=loc&reason=remote"))!;
        Assert.Single(filtered["items"]!.AsArray());
        Assert.Null(filtered["total"]);

        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/manager/held?cursor=nonsense")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/manager/held?type=Nope")).StatusCode);

        var completeness = (await client.GetFromJsonAsync<JsonObject>("/api/manager/completeness"))!;
        Assert.Equal(["projects", "types"], completeness.Select(p => p.Key).Order());
        var row = completeness["types"]!.AsArray()[0]!.AsObject();
        Assert.Equal(["acknowledged", "entityType", "excluded", "held", "name", "pending", "projectId"], row.Select(p => p.Key).Order());

        var status = (await client.GetFromJsonAsync<JsonObject>("/api/manager/status"))!;
        Assert.Equal(ManagerSyncDefaults.HeldRecordListLimit, status["heldRecords"]!.AsArray().Count);
        Assert.Equal(ManagerSyncDefaults.HeldRecordListLimit + 11, status["heldRecordCount"]!.GetValue<int>());
        Assert.Equal("Partial", status["lastCycleOutcome"]!.GetValue<string>());
        Assert.Equal("51 records are held and were not sent; see the held list.", status["lastCycleReason"]!.GetValue<string>());
        Assert.Equal(0, status["excludedRecordCount"]!.GetValue<int>());

        Assert.Empty(factory.Outbound.Requests);
    }

    /// <summary>Code review N4: a page size outside 1 to 200 is refused, not silently clamped; the bounds themselves work.</summary>
    [Fact]
    public async Task HeldPageSizeOutsideBoundsIsRefused()
    {
        using var factory = new OutboundRecordingServiceFactory();
        var client = factory.Authorized();
        Seed(factory);

        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/manager/held?pageSize=0")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/manager/held?pageSize=201")).StatusCode);
        var one = (await client.GetFromJsonAsync<JsonObject>("/api/manager/held?pageSize=1"))!;
        var max = (await client.GetFromJsonAsync<JsonObject>("/api/manager/held?pageSize=200"))!;

        Assert.Single(one["items"]!.AsArray());
        Assert.Equal(ManagerSyncDefaults.HeldRecordListLimit + 11, max["items"]!.AsArray().Count);
    }

    [Fact]
    public void DiagnosticReadsNeedNoApproval()
    {
        var text = ApiReferenceWriter.Render("http://127.0.0.1:5517", "/data/api-token",
            [new ApiEndpointInfo("GET", "/api/manager/held"), new ApiEndpointInfo("GET", "/api/manager/completeness")]);

        Assert.Contains("| `GET /api/manager/held` |  |  |", text, StringComparison.Ordinal);
        Assert.Contains("| `GET /api/manager/completeness` |  |  |", text, StringComparison.Ordinal);
    }

    private static Guid Seed(OutboundRecordingServiceFactory factory) => factory.WithDb(db =>
    {
        var project = new Project { Name = "Local", RemoteRepoUrl = "https://github.com/o/local.git" };
        db.Projects.Add(project);
        db.ManagerSyncStates.Add(new ManagerSyncState
        {
            Origin = ManagerSyncDefaults.DefaultOrigin,
            ConnectionStatus = ManagerSyncConnectionStatus.Connected,
            LastCycleOutcome = ManagerCycleOutcome.Partial,
            LastCycleAt = new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc),
            LastCycleReason = "51 records are held and were not sent; see the held list.",
        });
        db.ManagerSyncRecords.Add(new ManagerSyncRecord
        {
            EntityType = ManagerSyncEntityType.Projects, SourceId = project.Id, DtoHash = "p", Revision = 1,
            HeldReason = "remote repo url exceeds 2048 characters", HoldKind = ManagerHoldKind.Validator,
        });
        for (var i = 0; i < ManagerSyncDefaults.HeldRecordListLimit + 10; i++)
        {
            db.ManagerSyncRecords.Add(new ManagerSyncRecord
            {
                EntityType = ManagerSyncEntityType.FeatureDocs, SourceId = Guid.NewGuid(), DtoHash = "h", Revision = i + 2,
                HeldReason = "Document over 1 MB.", HoldKind = ManagerHoldKind.TooLarge,
            });
        }

        db.SaveChanges();
        return project.Id;
    });
}
