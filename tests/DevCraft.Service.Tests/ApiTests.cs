using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace DevCraft.Service.Tests;

public sealed class ServiceFactory : WebApplicationFactory<Program>
{
    public ServiceFactory()
    {
        Root = Path.Combine(Path.GetTempPath(), "devcraft-service-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Root);
        File.WriteAllText(Path.Combine(Root, "AppConfig.json"), "{ \"DataFolder\": \"" + Path.Combine(Root, "data").Replace("\\", "\\\\") + "\" }");
        Environment.SetEnvironmentVariable("DEVCRAFT_APPCONFIG", Path.Combine(Root, "AppConfig.json"));
        Environment.SetEnvironmentVariable("DEVCRAFT_DISABLE_LOOP", "1");
        Directory.CreateDirectory(Path.Combine(Root, "profile", ".DevCraft", "skills"));
        File.WriteAllText(Path.Combine(Root, "profile", ".DevCraft", "skills", "Review.md"), "# Review skill");
        File.WriteAllText(Path.Combine(Root, "profile", ".DevCraft", "configure.json"),
            "{ \"Skills\": [ { \"Slug\": \"review\", \"Name\": \"Review\", \"Path\": \"skills/Review.md\" } ] }");
        Environment.SetEnvironmentVariable("DEVCRAFT_PROFILE_HOME", Path.Combine(Root, "profile"));
    }

    public string Root { get; }

    public TestSecretStore Secrets { get; } = new();

    public TestTrelloApi Trello { get; } = new();

    /// <summary>Never the real keychain or Trello in tests.</summary>
    protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
    {
        builder.ConfigureServices(services =>
        {
            services.AddSingleton<DevCraft.Core.Secrets.ISecretStore>(Secrets);
            services.AddSingleton<DevCraft.Core.Watchers.ITrelloApiFactory>(new TestTrelloApiFactory(Trello));
        });
    }

    public string DataFolder => Path.Combine(Root, "data");

    public string Token => File.ReadAllText(Path.Combine(DataFolder, "api-token")).Trim();

    public HttpClient Authorized()
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token);
        return client;
    }

    public T WithDb<T>(Func<DevCraftDbContext, T> action)
    {
        using var scope = Services.CreateScope();
        var factory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<DevCraftDbContext>>();
        using var db = factory.CreateDbContext();
        return action(db);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        try
        {
            Directory.Delete(Root, recursive: true);
        }
        catch (IOException)
        {
        }
    }
}

[Collection("Service")]
public class ApiTests : IClassFixture<ServiceFactory>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly ServiceFactory _factory;

    public ApiTests(ServiceFactory factory)
    {
        _factory = factory;
        _factory.CreateClient().Dispose();
    }

    private (Guid FeatureId, Guid ProjectId) SeedFeature(FeatureStatus status)
    {
        return _factory.WithDb(db =>
        {
            var project = new Project { Name = "Svc" + Guid.NewGuid().ToString("N")[..6], RemoteRepoUrl = "https://example.test/r", Architecture = "# Arch" };
            var workItem = new WorkItem { Name = "Item", Number = (db.WorkItems.Max(w => (int?)w.Number) ?? 0) + 1, Status = WorkItemStatus.InProgress };
            var feature = new Feature { Name = "F", Status = status, Project = project, WorkItem = workItem };
            db.Features.Add(feature);
            db.SaveChanges();
            return (feature.Id, project.Id);
        });
    }

    [Fact]
    public async Task MissingToken_Returns401()
    {
        var response = await _factory.CreateClient().GetAsync("/api/workitems");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task ImportLibraryV1_AddsSkillsFromTheProfile()
    {
        var client = _factory.Authorized();

        var response = await client.PostAsync("/api/library/import-v1", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonObject>();
        Assert.True(body!["added"]!.GetValue<int>() + body["skipped"]!.GetValue<int>() >= 1);
        Assert.Contains(body["kinds"]!.AsArray(), k => k!["kind"]!.GetValue<string>() == "skills");
        Assert.True(_factory.WithDb(db => db.Skills.Any(s => s.Name == "Review" && s.Content == "# Review skill")));
    }

    [Fact]
    public async Task ImportFromUrl_BadUrl_Returns400()
    {
        var client = _factory.Authorized();

        var response = await client.PostAsJsonAsync("/api/workitems/import-url",
            new { system = "Jira", url = "not a url", agentSystemId = Guid.NewGuid(), modelId = Guid.NewGuid(), thinkingLevelId = (Guid?)null });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task ImportFromUrl_UnknownAgentSystem_Returns409()
    {
        var client = _factory.Authorized();

        var response = await client.PostAsJsonAsync("/api/workitems/import-url",
            new { system = "Jira", url = "https://example.atlassian.net/browse/PROJ-1", agentSystemId = Guid.NewGuid(), modelId = Guid.NewGuid(), thinkingLevelId = (Guid?)null });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains("agent system", (await response.Content.ReadFromJsonAsync<JsonObject>())!["error"]!.GetValue<string>());
    }

    [Fact]
    public async Task TrelloWatchers_NoneConfigured_ReturnsEmpty()
    {
        var client = _factory.Authorized();

        var list = await client.GetFromJsonAsync<JsonArray>("/api/watchers/trello");
        var polled = await (await client.PostAsync("/api/watchers/trello/poll", null)).Content.ReadFromJsonAsync<JsonArray>();

        Assert.Empty(list!);
        Assert.Empty(polled!);
    }

    [Fact]
    public async Task WorkItemDetail_WithInitPlan_IsWaitingForRepoGroup()
    {
        var id = _factory.WithDb(db =>
        {
            var item = new WorkItem { Name = "Planned", Number = (db.WorkItems.Max(w => (int?)w.Number) ?? 0) + 1, Status = WorkItemStatus.Ready, InitPlan = "{}" };
            db.WorkItems.Add(item);
            db.SaveChanges();
            return item.Id;
        });
        var client = _factory.Authorized();

        var detail = await client.GetFromJsonAsync<JsonObject>($"/api/workitems/{id}");

        Assert.True(detail!["waitingForRepoGroup"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Board_CardShowsRepoGroup()
    {
        var featureId = _factory.WithDb(db =>
        {
            var group = new RepoGroup { Name = "Main group", Path = "/tmp/devcraft-main" };
            var project = new Project { Name = "Grp" + Guid.NewGuid().ToString("N")[..6], RemoteRepoUrl = "https://example.test/g" };
            var item = new WorkItem { Name = "Item", Number = (db.WorkItems.Max(w => (int?)w.Number) ?? 0) + 1, Status = WorkItemStatus.InProgress };
            var feature = new Feature { Name = "F", Status = FeatureStatus.Research, Project = project, WorkItem = item, Repo = new Repo { Project = project, RepoGroup = group, FolderName = "g" } };
            db.Features.Add(feature);
            db.SaveChanges();
            return feature.Id;
        });
        var client = _factory.Authorized();

        var board = await client.GetFromJsonAsync<JsonObject>("/api/board");

        var card = board!["columns"]!.AsArray().SelectMany(c => c!["cards"]!.AsArray()).Single(c => c!["id"]!.GetValue<Guid>() == featureId);
        Assert.Equal("Main group", card!["repoGroup"]!.GetValue<string>());
    }

    [Fact]
    public async Task Health_NeedsNoToken()
    {
        var response = await _factory.CreateClient().GetAsync("/api/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Health_ReportsProductVersion()
    {
        var health = await _factory.CreateClient().GetFromJsonAsync<JsonObject>("/api/health");

        Assert.Equal("2.0.0-beta.3", health!["version"]!.GetValue<string>());
    }

    [Fact]
    public async Task CreateWorkItem_ThenList_ReturnsIt()
    {
        var client = _factory.Authorized();

        var created = await client.PostAsJsonAsync("/api/workitems", new { name = "Build the board", system = "AdHoc", automationLevel = "Gated" });
        created.EnsureSuccessStatusCode();
        var list = await client.GetFromJsonAsync<JsonArray>("/api/workitems");

        Assert.Contains(list!, item => item!["name"]!.GetValue<string>() == "Build the board" && item["status"]!.GetValue<string>() == "Unapproved");
    }

    [Fact]
    public async Task MarkReady_FromUnapproved_Succeeds()
    {
        var client = _factory.Authorized();
        var created = await (await client.PostAsJsonAsync("/api/workitems", new { name = "Ready me" })).Content.ReadFromJsonAsync<JsonObject>();

        var response = await client.PostAsync($"/api/workitems/{created!["id"]}/ready", null);
        var again = await client.PostAsync($"/api/workitems/{created["id"]}/ready", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
    }

    [Fact]
    public async Task Unblock_ReturnsFeatureToPreviousStatus()
    {
        var (featureId, _) = SeedFeature(FeatureStatus.Research);
        _factory.WithDb(db =>
        {
            new DevCraft.Core.Workflow.FeatureWorkflow(db, DevCraft.Core.SystemClock.Instance)
                .Block(featureId, DevCraft.Core.Workflow.LogAuthor.Operator, "need input");
            return 0;
        });
        var client = _factory.Authorized();

        var response = await client.PostAsJsonAsync($"/api/features/{featureId}/unblock", new { comment = "use option B" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(FeatureStatus.Research, _factory.WithDb(db => db.Features.Single(f => f.Id == featureId).Status));
    }

    [Fact]
    public async Task Complete_ImplementationWithPrJson_StoresPrDossier()
    {
        var (featureId, _) = SeedFeature(FeatureStatus.Implementation);
        var runId = _factory.WithDb(db =>
        {
            var run = new AgentRun { Kind = AgentRunKind.StepAgent, FeatureId = featureId, Status = FeatureStatus.Implementation };
            db.AgentRuns.Add(run);
            db.SaveChanges();
            return run.Id;
        });
        var client = _factory.Authorized();

        var response = await client.PostAsJsonAsync($"/api/runs/{runId}/complete-implementation",
            new { prTitle = "[WI-1] - Board", prDescription = "Adds the board.", branch = "john/feature/wi-1-board" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var doc = _factory.WithDb(db => db.FeatureDocs.Single(d => d.FeatureId == featureId && d.Type == FileType.PRDossier).Contents);
        Assert.StartsWith("# [WI-1] - Board", doc);
        Assert.Equal("john/feature/wi-1-board", _factory.WithDb(db => db.Features.Single(f => f.Id == featureId).Branch));
    }

    [Fact]
    public async Task UploadImage_ReturnsRelativeMarkdown()
    {
        var (featureId, _) = SeedFeature(FeatureStatus.Approval);
        var client = _factory.Authorized();
        using var content = new MultipartFormDataContent();
        var bytes = new ByteArrayContent([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        bytes.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        content.Add(bytes, "file", "screen shot.png");

        var response = await client.PostAsync($"/api/features/{featureId}/images", content);

        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<JsonObject>();
        var path = body!["path"]!.GetValue<string>();
        Assert.StartsWith($"images/{featureId}/", path);
        Assert.EndsWith(".png", path);
        Assert.Equal($"![screen shot]({path})", body["markdown"]!.GetValue<string>());
        Assert.True(File.Exists(Path.Combine(_factory.DataFolder, path)));
    }

    [Fact]
    public async Task UploadImage_NotAnImage_IsRejected()
    {
        var (featureId, _) = SeedFeature(FeatureStatus.Approval);
        var client = _factory.Authorized();
        using var content = new MultipartFormDataContent();
        content.Add(new ByteArrayContent("hello"u8.ToArray()), "file", "notes.txt");

        var response = await client.PostAsync($"/api/features/{featureId}/images", content);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task FeatureContext_IncludesProjectLibraryAndAgentItems()
    {
        var (featureId, projectId) = SeedFeature(FeatureStatus.Research);
        _factory.WithDb(db =>
        {
            var standard = new Standard { Name = "C# Standards", Content = "Use records." };
            db.ProjectStandards.Add(new ProjectStandard { ProjectId = projectId, Standard = standard });
            var system = new AgentSystem { Name = "Claude Code", Executable = "claude" };
            var model = new AgentSystemModel { Name = "opus", Value = "opus", AgentSystem = system };
            var agent = new Agent { Name = "Researcher", System = system, Model = model, Status = FeatureStatus.Research, ProjectId = projectId };
            agent.Skills.Add(new AgentSkill { Skill = new Skill { Name = "Deep Research", Content = "Search widely." } });
            db.Agents.Add(agent);
            db.SaveChanges();
            return 0;
        });
        var client = _factory.Authorized();

        var context = await client.GetFromJsonAsync<JsonObject>($"/api/features/{featureId}/context");

        Assert.Equal("# Arch", context!["project"]!["architecture"]!.GetValue<string>());
        Assert.Equal("Use records.", context["standards"]![0]!["content"]!.GetValue<string>());
        Assert.Equal("Deep Research", context["skills"]![0]!["name"]!.GetValue<string>());
        Assert.Equal("WI-" + context["workItem"]!["number"]!.GetValue<int>(), context["workItem"]!["titleId"]!.GetValue<string>());
    }

    [Fact]
    public async Task Board_GroupsFeaturesByStatus()
    {
        var (featureId, _) = SeedFeature(FeatureStatus.Planning);
        var client = _factory.Authorized();

        var board = await client.GetFromJsonAsync<JsonObject>("/api/board");

        var planning = board!["columns"]!.AsArray().Single(c => c!["status"]!.GetValue<string>() == "Planning");
        Assert.Contains(planning!["cards"]!.AsArray(), c => c!["id"]!.GetValue<Guid>() == featureId);
    }

    [Fact]
    public async Task Run_WaitingFeature_SetsRunRequested()
    {
        var (featureId, _) = SeedFeature(FeatureStatus.Discovery);
        var client = _factory.Authorized();

        var response = await client.PostAsync($"/api/features/{featureId}/run", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(_factory.WithDb(db => db.Features.Single(f => f.Id == featureId).RunRequested));
    }

    [Fact]
    public async Task PutDoc_ThenContext_ReturnsIt()
    {
        var (featureId, _) = SeedFeature(FeatureStatus.Research);
        var client = _factory.Authorized();

        var put = await client.PutAsJsonAsync($"/api/features/{featureId}/docs/Research", new { contents = "# Findings" });
        var context = await client.GetFromJsonAsync<JsonObject>($"/api/features/{featureId}/context");

        Assert.Equal(HttpStatusCode.OK, put.StatusCode);
        Assert.Contains(context!["docs"]!.AsArray(), d => d!["type"]!.GetValue<string>() == "Research" && d["contents"]!.GetValue<string>() == "# Findings");
    }

    [Fact]
    public async Task Settings_RoundTrip_WritesAppConfig()
    {
        var client = _factory.Authorized();
        var settings = await client.GetFromJsonAsync<JsonObject>("/api/settings");
        settings!["automation"]!["maxConcurrentAgents"] = 3;

        var put = await client.PutAsJsonAsync("/api/settings", settings);

        Assert.Equal(HttpStatusCode.OK, put.StatusCode);
        Assert.Contains("\"MaxConcurrentAgents\": 3", File.ReadAllText(Path.Combine(_factory.Root, "AppConfig.json")));
    }
}
