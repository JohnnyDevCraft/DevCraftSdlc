using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using DevCraft.Core.Domain;

namespace DevCraft.Service.Tests;

[Collection("Service")]
public class WorkInitInteractiveApiTests : IClassFixture<ServiceFactory>
{
    private readonly ServiceFactory _factory;

    public WorkInitInteractiveApiTests(ServiceFactory factory)
    {
        _factory = factory;
        _factory.CreateClient().Dispose();
    }

    private (Guid WorkItemId, Guid RunId) SeedOpenInit()
    {
        return _factory.WithDb(db =>
        {
            var project = new Project { Name = "Api-" + Guid.NewGuid().ToString("N")[..6] };
            var item = new WorkItem { Name = "ADO item", System = WorkItemSystem.ADO, Status = WorkItemStatus.Ready, Number = Random.Shared.Next(100_000, 900_000) };
            var run = new AgentRun { Kind = AgentRunKind.WorkInit, WorkItem = item };
            db.AddRange(project, item, run, new WorkItemProject { WorkItem = item, Project = project, Writes = true });
            db.SaveChanges();
            return (item.Id, run.Id);
        });
    }

    [Fact]
    public async Task Fail_WithAuthRequired_IsShownOnTheWorkItem()
    {
        var (workItemId, runId) = SeedOpenInit();
        var client = _factory.Authorized();

        var fail = await client.PostAsJsonAsync($"/api/runs/{runId}/fail", new { reason = "The Azure DevOps MCP needs a browser login.", authRequired = true });
        Assert.Equal(HttpStatusCode.OK, fail.StatusCode);

        var detail = await client.GetFromJsonAsync<JsonObject>($"/api/workitems/{workItemId}");
        Assert.Equal("Unapproved", detail!["status"]!.GetValue<string>());
        Assert.Contains("interactive sign-in", detail["lastError"]!.GetValue<string>());
        Assert.True(detail["initFailure"]!["authRequired"]!.GetValue<bool>());
        Assert.Equal(runId, detail["initFailure"]!["runId"]!.GetValue<Guid>());
    }

    [Fact]
    public async Task Fail_WithoutAuthRequired_OffersRerunWithoutTheFlag()
    {
        var (workItemId, runId) = SeedOpenInit();
        var client = _factory.Authorized();

        (await client.PostAsJsonAsync($"/api/runs/{runId}/fail", new { reason = "Unknown item." })).EnsureSuccessStatusCode();

        var detail = await client.GetFromJsonAsync<JsonObject>($"/api/workitems/{workItemId}");
        Assert.False(detail!["initFailure"]!["authRequired"]!.GetValue<bool>());
    }

    [Fact]
    public async Task InitInteractive_RefusedWhileInitRuns_AndForUnknownItems()
    {
        var (workItemId, _) = SeedOpenInit();
        var client = _factory.Authorized();

        var running = await client.PostAsync($"/api/workitems/{workItemId}/init-interactive", null);
        Assert.Equal(HttpStatusCode.Conflict, running.StatusCode);
        Assert.Contains("already running", await running.Content.ReadAsStringAsync());

        var detail = await client.GetFromJsonAsync<JsonObject>($"/api/workitems/{workItemId}");
        Assert.Null(detail!["initFailure"]);

        var unknown = await client.PostAsync($"/api/workitems/{Guid.NewGuid()}/init-interactive", null);
        Assert.Equal(HttpStatusCode.Conflict, unknown.StatusCode);
    }
}

[Collection("Service")]
public class ApiCachingTests : IClassFixture<ServiceFactory>
{
    private readonly ServiceFactory _factory;

    public ApiCachingTests(ServiceFactory factory)
    {
        _factory = factory;
        _factory.CreateClient().Dispose();
    }

    [Theory]
    [InlineData("/api/workitems")]
    [InlineData("/api/board")]
    [InlineData("/api/health")]
    public async Task ApiResponses_AreNeverCached(string path)
    {
        var response = await _factory.Authorized().GetAsync(path);

        response.EnsureSuccessStatusCode();
        Assert.True(response.Headers.CacheControl?.NoStore, $"{path} must send Cache-Control: no-store");
    }
}
