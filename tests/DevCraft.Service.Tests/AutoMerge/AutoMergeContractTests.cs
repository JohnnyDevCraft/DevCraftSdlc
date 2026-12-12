using System.Net.Http.Json;
using System.Text.Json.Nodes;
using DevCraft.Core.Domain;

namespace DevCraft.Service.Tests.AutoMerge;

/// <summary>TEST-112 (WI-145 R6): the Board, Feature details and the manifest carry the evaluator's status and text.</summary>
[Collection("Service")]
public sealed class AutoMergeContractTests : IDisposable
{
    private readonly ScriptedShellServiceFactory _factory = new();
    private readonly HttpClient _client;

    public AutoMergeContractTests() => _client = _factory.Authorized();

    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
    }

    private Guid Seed(FeatureStatus status) => _factory.WithDb(db =>
    {
        var feature = new Feature
        {
            Name = "Merge me", Status = status, Project = new Project { Name = "P" + Guid.NewGuid().ToString("N")[..6], RemoteRepoUrl = "https://github.com/o/r" },
            WorkItem = new WorkItem { Name = "W", Number = Random.Shared.Next(1000, 90000) }, PullRequestUrl = "https://github.com/o/r/pull/1", Branch = "feature/x",
        };
        db.Features.Add(feature);
        db.SaveChanges();
        return feature.Id;
    });

    private async Task<JsonObject> Detail(Guid id) => (await _client.GetFromJsonAsync<JsonObject>($"/api/features/{id}"))!;

    [Fact]
    public async Task CardAndDetailCarryTheSameStatusAndTheSwitchState()
    {
        var id = Seed(FeatureStatus.Approval);

        var detail = await Detail(id);
        var board = await _client.GetFromJsonAsync<JsonObject>("/api/board");
        var card = board!["columns"]!.AsArray().SelectMany(c => c!["cards"]!.AsArray()).Single(c => c!["id"]!.GetValue<Guid>() == id)!;

        Assert.Equal(card["autoMerge"]!.ToJsonString(), detail["card"]!["autoMerge"]!.ToJsonString());
        Assert.False(card["autoMerge"]!["on"]!.GetValue<bool>());
        Assert.Contains("master switch", card["autoMerge"]!["state"]!.GetValue<string>(), StringComparison.Ordinal);
        var reasons = detail["autoMergeReasons"]!.AsArray();
        Assert.Equal(card["autoMerge"]!["reason"]!.GetValue<string>(), reasons[0]!["text"]!.GetValue<string>());
        Assert.Contains(reasons, r => r!["code"]!.GetValue<string>() == "switch-both-off");
        // A read never asks GitHub (R6).
        Assert.DoesNotContain(_factory.Shell.Commands, c => c.StartsWith("gh", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ASwitchChangeShowsAtOnce()
    {
        var id = Seed(FeatureStatus.Approval);
        var project = (await Detail(id))["card"]!["project"]!["id"]!.GetValue<Guid>();

        await _client.PutAsJsonAsync("/api/settings/auto-merge", new { enabled = true });
        Assert.Equal("Automatic merge is off for this Project.", (await Detail(id))["card"]!["autoMerge"]!["state"]!.GetValue<string>());
        await _client.PutAsJsonAsync($"/api/projects/{project}/auto-merge", new { enabled = true });
        Assert.True((await Detail(id))["card"]!["autoMerge"]!["on"]!.GetValue<bool>());
    }

    [Fact]
    public async Task OutsideApprovalThereIsNoStatus()
    {
        var detail = await Detail(Seed(FeatureStatus.Planning));

        Assert.Null(detail["card"]!["autoMerge"]);
        Assert.Null(detail["autoMergeReasons"]);
    }
}
