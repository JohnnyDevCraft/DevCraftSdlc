using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using DevCraft.Core.Library;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace DevCraft.Service.Tests;

/// <summary>TEST-045: <c>POST /api/library/import-repo</c> refuses other hosts and a malformed catalog cleanly (TASK-067, R6.5).</summary>
[Collection("Service")]
public class LibraryImportRepoApiTests : IClassFixture<ServiceFactory>
{
    private const string Url = "https://github.com/JohnnyDevCraft/DevCraft.Library.git";
    private readonly ServiceFactory _factory;

    public LibraryImportRepoApiTests(ServiceFactory factory)
    {
        _factory = factory;
        _factory.CreateClient().Dispose();
    }

    private HttpClient Client(string fixture)
    {
        var factory = _factory.WithWebHostBuilder(b => b.ConfigureServices(s => s.AddSingleton<ILibraryRepoFetcher>(new FixtureFetcher(fixture))));
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", _factory.Token);
        return client;
    }

    private string Fixture(string catalog)
    {
        var root = Directory.CreateDirectory(Path.Combine(_factory.Root, "repo-fixture-" + Guid.NewGuid().ToString("N")[..6])).FullName;
        Directory.CreateDirectory(Path.Combine(root, "skills"));
        File.WriteAllText(Path.Combine(root, "skills", "one.md"), "# One");
        File.WriteAllText(Path.Combine(root, "catalog.json"), catalog);
        return root;
    }

    [Theory]
    [InlineData("https://gitlab.com/owner/repo.git")]
    [InlineData("https://example.test/owner/repo")]
    [InlineData("not a url")]
    public async Task NonGitHubUrlRefusedNamingGitHub(string url)
    {
        var response = await Client(Fixture("{}")).PostAsJsonAsync("/api/library/import-repo", new { url });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonObject>();
        Assert.Contains("GitHub", body!["error"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task MalformedCatalogIs400()
    {
        var response = await Client(Fixture("{ \"Skills\": [ { \"Name\": ")).PostAsJsonAsync("/api/library/import-repo", new { url = Url });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonObject>();
        Assert.Contains("catalog.json", body!["error"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task RepeatIsSafe()
    {
        var name = "Repo Skill " + Guid.NewGuid().ToString("N")[..6];
        var client = Client(Fixture($$"""{ "Skills": [ { "Slug": "one", "Name": "{{name}}", "Path": "skills/one.md" } ] }"""));

        var first = await (await client.PostAsJsonAsync("/api/library/import-repo", new { url = Url })).Content.ReadFromJsonAsync<JsonObject>();
        var second = await (await client.PostAsJsonAsync("/api/library/import-repo", new { url = Url })).Content.ReadFromJsonAsync<JsonObject>();

        Assert.Equal(1, first!["added"]!.GetValue<int>());
        Assert.Equal(0, second!["added"]!.GetValue<int>());
        Assert.Equal(1, second["unchanged"]!.GetValue<int>());
        Assert.Equal(1, _factory.WithDb(db => db.Skills.Count(s => s.Name == name)));
    }
}
