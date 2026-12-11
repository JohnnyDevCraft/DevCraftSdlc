using System.Net.Http.Json;
using System.Text.Json.Nodes;
using DevCraft.Core.Domain;
using DevCraft.Core.Tests;

namespace DevCraft.Service.Tests.LocalGit;

/// <summary>
/// TEST-094 (WI-143 R8.6, R9.1): in a Work Item with a PR Feature and a local-only Feature, each row and card says which
/// path it takes, read live from the copy; the merged state is per Feature.
/// </summary>
[Collection("Service")]
public sealed class MixedWorkItemTests : IClassFixture<ServiceFactory>, IDisposable
{
    private readonly ServiceFactory _factory;
    private readonly GitSandbox _sandbox = new();

    public MixedWorkItemTests(ServiceFactory factory)
    {
        _factory = factory;
        _factory.CreateClient().Dispose();
    }

    public void Dispose() => _sandbox.Dispose();

    [Fact]
    public async Task LocalAndPrFeaturesEachReviewedOnTheirPath()
    {
        var suffix = Guid.NewGuid().ToString("N")[..6];
        _sandbox.CreateLocalOnly("solo" + suffix);
        var (itemId, prId, localId) = _factory.WithDb(db =>
        {
            var group = new RepoGroup { Name = "Mixed" + suffix, Path = _sandbox.Root, SortOrder = 90 };
            var remote = new Project { Name = "Remote" + suffix, RemoteRepoUrl = "https://example.test/remote" };
            var solo = new Project { Name = "Solo" + suffix, RemoteRepoUrl = "" };
            var item = new WorkItem { Name = "Mixed", Number = Random.Shared.Next(100_000, 900_000), Status = WorkItemStatus.InProgress, AutomationLevel = AutomationLevel.None };
            var pr = new Feature { Name = "PR", Status = FeatureStatus.Approval, Project = remote, WorkItem = item, PullRequestUrl = "https://github.com/o/r/pull/9", Branch = "b" };
            var local = new Feature
            {
                Name = "Local", Status = FeatureStatus.Approval, Project = solo, WorkItem = item, Branch = "feature/x",
                Repo = new Repo { Project = solo, RepoGroup = group, FolderName = "solo" + suffix },
            };
            db.Features.AddRange(pr, local);
            db.SaveChanges();
            return (item.Id, pr.Id, local.Id);
        });
        var client = _factory.Authorized();

        var rows = (await client.GetFromJsonAsync<JsonObject>($"/api/workitems/{itemId}"))!["features"]!.AsArray()
            .ToDictionary(r => r!["id"]!.GetValue<Guid>());
        var cards = (await client.GetFromJsonAsync<JsonObject>("/api/board"))!["columns"]!.AsArray()
            .SelectMany(c => c!["cards"]!.AsArray()).ToDictionary(c => c!["id"]!.GetValue<Guid>());

        Assert.True(rows[localId]!["localOnly"]!.GetValue<bool>());
        Assert.False(rows[prId]!["localOnly"]!.GetValue<bool>());
        Assert.True(cards[localId]!["localOnly"]!.GetValue<bool>());
        Assert.False(cards[prId]!["localOnly"]!.GetValue<bool>());
        Assert.Equal("None", rows[localId]!["localMergeStatus"]!.GetValue<string>());
    }
}
