using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;

namespace DevCraft.Service.Tests;

[Collection("Service")]
public class V1ImportApiTests : IClassFixture<ServiceFactory>
{
    private const string FeatureFolder = "44444444-4444-4444-4444-444444444444";
    private readonly ServiceFactory _factory;

    public V1ImportApiTests(ServiceFactory factory)
    {
        _factory = factory;
        _factory.CreateClient().Dispose();
    }

    private string Profile => Path.Combine(_factory.Root, "profile", ".DevCraft");

    private string SeedProjects()
    {
        var copy = Path.Combine(_factory.Root, "Source", "work", "shop");
        Directory.CreateDirectory(copy);
        var json = copy.Replace("\\", "\\\\");
        Directory.CreateDirectory(Path.Combine(Profile, "features", FeatureFolder, "notes"));
        File.WriteAllText(Path.Combine(Profile, "features", "projects.json"), $$"""
            { "Projects": [ { "id": "shop-project", "name": "Shop", "repo-remote": "github.com/acme/shop",
              "working-copies": [ { "path": "{{json}}" } ],
              "features": [ { "feature-name": "Cart", "folder-name": "{{FeatureFolder}}", "storage-type": "system-central", "status": "Planning" } ] } ] }
            """);
        File.WriteAllText(Path.Combine(Profile, "features", FeatureFolder, "spec.md"), "# Cart\n\n## Overview\n\nA cart.\n\n## Acceptance Criteria\n\n- Totals add up.\n");
        File.WriteAllText(Path.Combine(Profile, "features", FeatureFolder, "notes", "ideas.md"), "# Ideas");
        return copy;
    }

    [Fact]
    public async Task ImportProjects_CreatesProjectRepoGroupFeatureAndWorkItem()
    {
        SeedProjects();
        var client = _factory.Authorized();

        var response = await client.PostAsync("/api/projects/import-v1", null);
        var body = (await response.Content.ReadFromJsonAsync<JsonObject>())!;
        var second = (await (await client.PostAsync("/api/projects/import-v1", null)).Content.ReadFromJsonAsync<JsonObject>())!;

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(1, body["projectsAdded"]!.GetValue<int>());
        Assert.Equal(1, body["reposAdded"]!.GetValue<int>());
        Assert.Equal(1, body["featuresAdded"]!.GetValue<int>());
        Assert.Equal(1, body["attachmentsAdded"]!.GetValue<int>());
        Assert.Equal(0, second["featuresAdded"]!.GetValue<int>());
        Assert.Equal(1, second["featuresSkipped"]!.GetValue<int>());
        var featureId = _factory.WithDb(db => db.Features.Single(f => f.Name == "Cart").Id);
        var detail = (await client.GetFromJsonAsync<JsonObject>($"/api/features/{featureId}"))!;
        var attachment = detail["docs"]!.AsArray().Single(d => d!["type"]!.GetValue<string>() == "Attachment")!;
        Assert.Equal("notes/ideas.md", attachment["fileName"]!.GetValue<string>());
        Assert.Equal("# Ideas", attachment["contents"]!.GetValue<string>());
        var item = _factory.WithDb(db => db.WorkItems.Single(w => w.Name == "Cart"));
        Assert.Equal("A cart.", item.Description);
        Assert.Equal("- Totals add up.", item.AcceptanceCriteria);
    }

    [Fact]
    public async Task ImportSituation_CopiesPeople()
    {
        Directory.CreateDirectory(Path.Combine(Profile, "situation"));
        File.WriteAllText(Path.Combine(Profile, "situation", "people.json"),
            """[ { "RowId": "aaaaaaaabbbbccccddddeeeeeeeeeeee", "FirstName": "Grace", "LastName": "Hopper", "Status": "ACTIVE" } ]""");
        var client = _factory.Authorized();

        var response = await client.PostAsync("/api/situation/import-v1", null);
        var body = (await response.Content.ReadFromJsonAsync<JsonObject>())!;

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(1, body["peopleAdded"]!.GetValue<int>());
        Assert.True(_factory.WithDb(db => db.People.Any(p => p.LastName == "Hopper")));
    }

    [Fact]
    public async Task ImportEndpoints_RequireTheBearerToken()
    {
        var anonymous = _factory.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsync("/api/projects/import-v1", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsync("/api/situation/import-v1", null)).StatusCode);
    }

    [Fact]
    public async Task AttachmentDocs_CannotBeEditedThroughTheTypeEndpoint()
    {
        var featureId = _factory.WithDb(db =>
        {
            var project = new DevCraft.Core.Domain.Project { Name = "Docs" + Guid.NewGuid().ToString("N")[..6], RemoteRepoUrl = "https://example.test/d" };
            var item = new DevCraft.Core.Domain.WorkItem { Name = "Docs", Number = (db.WorkItems.Max(w => (int?)w.Number) ?? 0) + 1 };
            var feature = new DevCraft.Core.Domain.Feature { Name = "Docs", Project = project, WorkItem = item };
            db.Features.Add(feature);
            db.SaveChanges();
            return feature.Id;
        });

        var response = await _factory.Authorized().PutAsJsonAsync($"/api/features/{featureId}/docs/Attachment", new { contents = "x" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
