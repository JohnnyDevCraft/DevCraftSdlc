using System.Text.Json.Nodes;
using DevCraft.Core.Api;
using DevCraft.Core.Domain;

namespace DevCraft.Service.Tests;

/// <summary>Each confirmable endpoint gets its own confirm field from the client (Beta 12 TEST-004).</summary>
[Collection("Service")]
public sealed class ConfirmConventionTests : IClassFixture<ServiceFactory>
{
    private readonly ServiceFactory _factory;

    public ConfirmConventionTests(ServiceFactory factory) => _factory = factory;

    private Guid SeedFeature(FeatureStatus status) => _factory.WithDb(db =>
    {
        var project = new Project { Name = "Confirm" + Guid.NewGuid().ToString("N")[..6] };
        var workItem = new WorkItem { Name = "Item", Number = (db.WorkItems.Max(w => (int?)w.Number) ?? 0) + 1, Status = WorkItemStatus.InProgress };
        var feature = new Feature { Name = "F", Status = status, Project = project, WorkItem = workItem };
        db.Features.Add(feature);
        db.SaveChanges();
        return feature.Id;
    });

    [Fact]
    public async Task MoveAlwaysAsksFirst()
    {
        var id = SeedFeature(FeatureStatus.Implementation);
        var client = ServiceApiClients.Create(_factory, out var recorder);
        var asked = new List<string>();

        var result = await client.SendConfirmedAsync(HttpMethod.Post, $"/api/features/{id}/move",
            new JsonObject { ["target"] = "Approval" }, warning => { asked.Add(warning); return true; });

        Assert.True(result.IsSuccess, result.Message);
        Assert.Single(asked);
        Assert.Equal(2, recorder.Requests.Count);
        Assert.False(JsonNode.Parse(recorder.Requests[0].Body!)!["confirmed"]!.GetValue<bool>());
        Assert.True(JsonNode.Parse(recorder.Requests[1].Body!)!["confirmed"]!.GetValue<bool>());
        Assert.Equal(FeatureStatus.Approval, _factory.WithDb(db => db.Features.Single(f => f.Id == id).Status));
    }

    [Fact]
    public async Task DeclinedMoveChangesNothing()
    {
        var id = SeedFeature(FeatureStatus.Implementation);
        var client = ServiceApiClients.Create(_factory, out var recorder);

        var result = await client.SendConfirmedAsync(HttpMethod.Post, $"/api/features/{id}/move",
            new JsonObject { ["target"] = "Approval" }, _ => false);

        Assert.Equal(ApiResultKind.Declined, result.Kind);
        Assert.Single(recorder.Requests);
        Assert.Equal(FeatureStatus.Implementation, _factory.WithDb(db => db.Features.Single(f => f.Id == id).Status));
    }

    [Fact]
    public async Task CompleteSentUnconfirmedFirst()
    {
        var id = SeedFeature(FeatureStatus.Approval);
        var client = ServiceApiClients.Create(_factory, out var recorder);
        var asked = 0;

        await client.SendConfirmedAsync(HttpMethod.Post, $"/api/features/{id}/complete", null, _ => { asked++; return true; });

        Assert.False(JsonNode.Parse(recorder.Requests[0].Body!)!["confirmed"]!.GetValue<bool>());
        Assert.True(asked <= 1);
    }

    [Fact]
    public async Task ResetSendsExpectedFeatureIds()
    {
        var holder = Guid.NewGuid();
        var client = ServiceApiClients.Create(_factory, out var recorder);

        await client.SendConfirmedAsync(HttpMethod.Post, $"/api/repos/{Guid.NewGuid()}/reset", null, _ => true, [holder]);

        var body = JsonNode.Parse(recorder.Requests[0].Body!)!;
        Assert.False(body["confirmed"]!.GetValue<bool>());
        Assert.Equal(holder, body["expectedFeatureIds"]![0]!.GetValue<Guid>());
    }

    [Fact]
    public async Task WorkItemLinkEndpointsUseTheirOwnFields()
    {
        var (itemId, projectId) = _factory.WithDb(db =>
        {
            var project = new Project { Name = "Link" + Guid.NewGuid().ToString("N")[..6] };
            var item = new WorkItem { Name = "Links", Number = (db.WorkItems.Max(w => (int?)w.Number) ?? 0) + 1 };
            db.Projects.Add(project);
            db.WorkItems.Add(item);
            db.SaveChanges();
            return (item.Id, project.Id);
        });
        var client = ServiceApiClients.Create(_factory, out var recorder);

        var added = await client.SendConfirmedAsync(HttpMethod.Post, $"/api/workitems/{itemId}/projects",
            new JsonObject { ["projectId"] = projectId, ["writes"] = true }, _ => true);
        await client.SendConfirmedAsync(HttpMethod.Put, $"/api/workitems/{itemId}/projects/{projectId}", new JsonObject { ["writes"] = false }, _ => true);
        await client.SendConfirmedAsync(HttpMethod.Put, $"/api/workitems/{itemId}", new JsonObject { ["name"] = "Renamed" }, _ => true);
        await client.SendConfirmedAsync(HttpMethod.Delete, $"/api/workitems/{itemId}/projects/{projectId}", null, _ => true);

        Assert.True(added.IsSuccess, added.Message);
        Assert.Contains("\"confirm\":false", recorder.Requests[0].Body);
        Assert.Contains(recorder.Requests, r => r.Method == "PUT" && r.Path.EndsWith($"/projects/{projectId}") && r.Body!.Contains("\"confirm\":"));
        Assert.Contains(recorder.Requests, r => r.Method == "PUT" && r.Path == $"/api/workitems/{itemId}" && r.Body!.Contains("\"confirmProjects\":false"));
        Assert.Contains(recorder.Requests, r => r.Method == "DELETE" && r.Path == $"/api/workitems/{itemId}/projects/{projectId}");
        Assert.Equal("Renamed", _factory.WithDb(db => db.WorkItems.Single(w => w.Id == itemId).Name));
    }

    [Fact]
    public void QueryConventionAddsConfirmOnlyWhenConfirmed()
    {
        Assert.Equal("/api/workitems/a/projects/b", ConfirmConventions.Path(ConfirmField.QueryConfirm, "/api/workitems/a/projects/b", false));
        Assert.Equal("/api/workitems/a/projects/b?confirm=true", ConfirmConventions.Path(ConfirmField.QueryConfirm, "/api/workitems/a/projects/b", true));
        Assert.Null(ConfirmConventions.For(HttpMethod.Post, "/api/features/x/cancel"));
    }
}
