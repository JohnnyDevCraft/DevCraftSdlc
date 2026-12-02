using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using DevCraft.Core.Library;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace DevCraft.Service.Tests;

/// <summary>Serves a fixture folder shaped like DevCraft.DotNet instead of cloning.</summary>
internal sealed class FixtureFetcher(string folder) : ILibraryRepoFetcher
{
    public Task<LibraryFetchResult<T>> WithRepoAsync<T>(string url, Func<string, T> use, CancellationToken cancellationToken = default)
    {
        var source = GitHubLibraryFetcher.Validate(url, out var error);
        return Task.FromResult(source is null ? LibraryFetchResult<T>.Fail(error!) : new LibraryFetchResult<T>(true, null, use(folder), source));
    }
}

[Collection("Service")]
public class LibraryImportApiTests : IClassFixture<ServiceFactory>
{
    private readonly ServiceFactory _factory;

    public LibraryImportApiTests(ServiceFactory factory)
    {
        _factory = factory;
        _factory.CreateClient().Dispose();
    }

    private string Fixture()
    {
        var root = Path.Combine(_factory.Root, "dotnet-fixture-" + Guid.NewGuid().ToString("N")[..6]);
        var catalog = new JsonObject();
        foreach (var (key, folder, count) in new[] { ("Architectures", "architectures", 9), ("Standards", "standards", 4), ("ProjectTypes", "project-types", 3) })
        {
            Directory.CreateDirectory(Path.Combine(root, folder));
            var entries = new JsonArray();
            for (var i = 1; i <= count; i++)
            {
                var name = $"Fixture {key} {i} {root[^6..]}";
                File.WriteAllText(Path.Combine(root, folder, $"item{i}.md"), $"# {name}");
                entries.Add(new JsonObject { ["Slug"] = $"{folder}-{i}", ["Name"] = name, ["Description"] = "", ["Path"] = $"{folder}/item{i}.md" });
            }

            catalog[key] = entries;
        }

        File.WriteAllText(Path.Combine(root, "catalog.json"), catalog.ToJsonString());
        return root;
    }

    private HttpClient Client(string fixture)
    {
        var factory = _factory.WithWebHostBuilder(b => b.ConfigureServices(s => s.AddSingleton<ILibraryRepoFetcher>(new FixtureFetcher(fixture))));
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", _factory.Token);
        return client;
    }

    [Fact]
    public async Task ImportRepo_ReturnsReport_AndSecondImportIsUnchanged()
    {
        var client = Client(Fixture());

        var first = await client.PostAsJsonAsync("/api/library/import-repo", new { url = "https://github.com/JohnnyDevCraft/DevCraft.DotNet.git" });
        var second = await client.PostAsJsonAsync("/api/library/import-repo", new { url = "https://github.com/JohnnyDevCraft/DevCraft.DotNet.git" });

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var report = await first.Content.ReadFromJsonAsync<JsonObject>();
        Assert.Equal(16, report!["added"]!.GetValue<int>());
        Assert.Equal("github.com/JohnnyDevCraft/DevCraft.DotNet", report["source"]!.GetValue<string>());
        var kinds = report["kinds"]!.AsArray().ToDictionary(k => k!["kind"]!.GetValue<string>(), k => k!["added"]!.GetValue<int>());
        Assert.Equal((9, 4, 3), (kinds["architectures"], kinds["standards"], kinds["templates"]));
        var again = await second.Content.ReadFromJsonAsync<JsonObject>();
        Assert.Equal(16, again!["unchanged"]!.GetValue<int>());
        Assert.Equal(0, again["added"]!.GetValue<int>());
    }

    [Fact]
    public async Task ImportRepo_InvalidUrl_Returns400()
    {
        var response = await Client(Fixture()).PostAsJsonAsync("/api/library/import-repo", new { url = "https://gitlab.com/o/r" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
