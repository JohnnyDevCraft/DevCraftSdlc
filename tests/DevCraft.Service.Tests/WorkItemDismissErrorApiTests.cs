using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using DevCraft.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Service.Tests;

/// <summary>Dismissing a Work Item's last error (WI-4 R2.2–R2.4) and the repo group per feature (R4.3).</summary>
[Collection("Service")]
public class WorkItemDismissErrorApiTests : IClassFixture<ServiceFactory>
{
    private static readonly DateTime RaisedAt = new DateTime(2026, 12, 2, 10, 0, 0, DateTimeKind.Utc).AddTicks(1_234_560);
    private readonly ServiceFactory _factory;

    public WorkItemDismissErrorApiTests(ServiceFactory factory)
    {
        _factory = factory;
        _factory.CreateClient().Dispose();
    }

    private Guid SeedItem(Action<WorkItem>? arrange = null)
    {
        return _factory.WithDb(db =>
        {
            var item = new WorkItem { Name = "Failing item", Number = Random.Shared.Next(100_000, 900_000), Status = WorkItemStatus.Unapproved };
            arrange?.Invoke(item);
            db.WorkItems.Add(item);
            db.SaveChanges();
            return item.Id;
        });
    }

    private async Task<JsonObject> Detail(HttpClient client, Guid id) =>
        (await client.GetFromJsonAsync<JsonObject>($"/api/workitems/{id}"))!;

    private static Task<HttpResponseMessage> Dismiss(HttpClient client, Guid id, JsonNode? errorAt) =>
        client.PostAsJsonAsync($"/api/workitems/{id}/dismiss-error", new JsonObject { ["errorAt"] = errorAt });

    [Fact]
    public async Task Dismiss_MatchingError_IsSavedAndKeepsText()
    {
        var id = SeedItem(i => i.SetError("WorkInit failed: boom", RaisedAt));
        var client = _factory.Authorized();
        var before = await Detail(client, id);
        Assert.False(before["lastErrorDismissed"]!.GetValue<bool>());

        var response = await Dismiss(client, id, JsonValue.Create(before["lastErrorAt"]!.GetValue<string>()));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var after = await Detail(client, id);
        Assert.True(after["lastErrorDismissed"]!.GetValue<bool>());
        Assert.Equal("WorkInit failed: boom", after["lastError"]!.GetValue<string>());
    }

    [Fact]
    public async Task Dismiss_UnknownWorkItem_Returns404()
    {
        var response = await Dismiss(_factory.Authorized(), Guid.NewGuid(), null);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Dismiss_OlderErrorAt_Returns409AndChangesNothing()
    {
        var id = SeedItem(i => i.SetError("newer", RaisedAt));
        var client = _factory.Authorized();

        var response = await Dismiss(client, id, JsonValue.Create(RaisedAt.AddMinutes(-5)));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonObject>();
        Assert.False(body!["ok"]!.GetValue<bool>());
        Assert.Contains("newer error", body["error"]!.GetValue<string>());
        Assert.Null(_factory.WithDb(db => db.WorkItems.Single(w => w.Id == id).LastErrorDismissedAt));
    }

    [Fact]
    public async Task Dismiss_NoCurrentError_Returns409()
    {
        var id = SeedItem();

        var response = await Dismiss(_factory.Authorized(), id, null);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains("no error to dismiss", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task NewErrorWithSameText_AfterDismissal_ShowsAgain()
    {
        var id = SeedItem(i => i.SetError("same", RaisedAt));
        var client = _factory.Authorized();
        var before = await Detail(client, id);
        (await Dismiss(client, id, JsonValue.Create(before["lastErrorAt"]!.GetValue<string>()))).EnsureSuccessStatusCode();

        _factory.WithDb(db =>
        {
            db.WorkItems.Single(w => w.Id == id).SetError("same", DateTime.UtcNow.AddSeconds(1));
            return db.SaveChanges();
        });

        Assert.False((await Detail(client, id))["lastErrorDismissed"]!.GetValue<bool>());
    }

    [Fact]
    public async Task NewErrorRaisedBeforeTheDismissalTime_StillShows()
    {
        // The engine can raise a new error while the dismiss call is in flight (R2.7). Its time is earlier than the
        // dismiss request, so the dismissal must record the occurrence it dismissed, not the server's current time.
        var id = SeedItem(i => i.SetError("first", RaisedAt));
        var client = _factory.Authorized();
        var before = await Detail(client, id);
        (await Dismiss(client, id, JsonValue.Create(before["lastErrorAt"]!.GetValue<string>()))).EnsureSuccessStatusCode();

        _factory.WithDb(db =>
        {
            db.WorkItems.Single(w => w.Id == id).SetError("second", RaisedAt.AddMilliseconds(1));
            return db.SaveChanges();
        });

        var after = await Detail(client, id);
        Assert.Equal("second", after["lastError"]!.GetValue<string>());
        Assert.False(after["lastErrorDismissed"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Dismiss_LegacyErrorWithNoTime_AcceptsNullErrorAt()
    {
        var id = SeedItem(i => i.LastError = "legacy failure");
        var client = _factory.Authorized();
        var before = await Detail(client, id);
        Assert.Null(before["lastErrorAt"]);

        var response = await Dismiss(client, id, null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True((await Detail(client, id))["lastErrorDismissed"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Dismiss_ChangesNothingElse()
    {
        var id = SeedItem(i =>
        {
            i.Status = WorkItemStatus.Ready;
            i.InitPlan = "{\"features\":[]}";
            i.SetError("WorkInit failed: sign-in", RaisedAt);
        });
        _factory.WithDb(db =>
        {
            db.AgentRuns.Add(new AgentRun { Kind = AgentRunKind.WorkInit, WorkItemId = id, EndedAt = RaisedAt, Outcome = AgentRunOutcome.Failed, Reported = true, Payload = "auth" });
            return db.SaveChanges();
        });
        var client = _factory.Authorized();
        var before = await Detail(client, id);
        var runsBefore = Snapshot(id);

        (await Dismiss(client, id, JsonValue.Create(before["lastErrorAt"]!.GetValue<string>()))).EnsureSuccessStatusCode();

        var after = await Detail(client, id);
        after.Remove("lastErrorDismissed");
        before.Remove("lastErrorDismissed");
        Assert.Equal(before.ToJsonString(), after.ToJsonString());
        Assert.Equal(runsBefore, Snapshot(id));
    }

    private string Snapshot(Guid id) => _factory.WithDb(db =>
    {
        var item = db.WorkItems.AsNoTracking().Single(w => w.Id == id);
        var runs = db.AgentRuns.AsNoTracking().Where(r => r.WorkItemId == id).OrderBy(r => r.Id).ToList();
        var logs = db.FeatureLogs.AsNoTracking().Count(l => l.Feature.WorkItemId == id);
        return System.Text.Json.JsonSerializer.Serialize(new
        {
            item.Status,
            item.InitPlan,
            item.LastError,
            item.LastErrorAt,
            runs = runs.Select(r => new { r.Id, r.Kind, r.Outcome, r.EndedAt, r.Reported, r.Payload }),
            logs,
        });
    });

    [Fact]
    public async Task Dismiss_PublishesWorkItemEvent()
    {
        var id = SeedItem(i => i.SetError("boom", RaisedAt));
        var client = _factory.Authorized();
        var before = await Detail(client, id);
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var stream = await client.GetAsync("/api/events", HttpCompletionOption.ResponseHeadersRead, cancel.Token);
        using var reader = new StreamReader(await stream.Content.ReadAsStreamAsync(cancel.Token));
        await reader.ReadLineAsync(cancel.Token); // ": connected"

        (await Dismiss(client, id, JsonValue.Create(before["lastErrorAt"]!.GetValue<string>()))).EnsureSuccessStatusCode();

        string? line;
        do
        {
            line = await reader.ReadLineAsync(cancel.Token);
        }
        while (line is not null && !(line.Contains("\"workitem\"") && line.Contains(id.ToString())));

        Assert.NotNull(line);
    }

    [Fact]
    public async Task Detail_FeaturesCarryTheirRepoGroup()
    {
        var (id, assigned, unassigned) = _factory.WithDb(db =>
        {
            var group = new RepoGroup { Name = "A-" + Guid.NewGuid().ToString("N")[..6], Path = "/tmp/a" };
            var project = new Project { Name = "P-" + Guid.NewGuid().ToString("N")[..6] };
            var repo = new Repo { Project = project, RepoGroup = group, FolderName = "p" };
            var item = new WorkItem { Name = "Two features", Number = Random.Shared.Next(100_000, 900_000), Status = WorkItemStatus.InProgress };
            var withRepo = new Feature { Name = "With repo", Project = project, WorkItem = item, Repo = repo, Branch = "feature/x" };
            var withoutRepo = new Feature { Name = "Without repo", Project = project, WorkItem = item };
            db.AddRange(group, project, repo, item, withRepo, withoutRepo);
            db.SaveChanges();
            return (item.Id, (withRepo.Id, group.Name), withoutRepo.Id);
        });

        var features = (await Detail(_factory.Authorized(), id))["features"]!.AsArray();

        var first = features.Single(f => f!["id"]!.GetValue<Guid>() == assigned.Item1)!;
        var second = features.Single(f => f!["id"]!.GetValue<Guid>() == unassigned)!;
        Assert.Equal(assigned.Item2, first["repoGroup"]!.GetValue<string>());
        Assert.True(second.AsObject().ContainsKey("repoGroup"));
        Assert.Null(second["repoGroup"]);
        Assert.Null(second["branch"]);
    }
}
