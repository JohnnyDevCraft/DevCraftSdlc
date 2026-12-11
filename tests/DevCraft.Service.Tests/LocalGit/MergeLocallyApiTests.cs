using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using DevCraft.Core.Domain;
using DevCraft.Core.Workflow;
using DevCraft.Core.Tests;
using DevCraft.Service.Operations;
using Microsoft.Extensions.DependencyInjection;

namespace DevCraft.Service.Tests.LocalGit;

/// <summary>
/// <c>POST /api/features/{id}/merge-locally</c> (WI-143 R10, TEST-096, 097, 099, 101, 115): the preview, the confirmed
/// merge through the engine gate, and the refusals the service adds to the Core checks.
/// </summary>
[Collection("Service")]
public sealed class MergeLocallyApiTests : IClassFixture<ServiceFactory>, IDisposable
{
    private readonly ServiceFactory _factory;
    private readonly GitSandbox _sandbox = new();

    public MergeLocallyApiTests(ServiceFactory factory)
    {
        _factory = factory;
        _factory.CreateClient().Dispose();
    }

    public void Dispose() => _sandbox.Dispose();


    [Fact]
    public async Task PreviewShowsRepoBranchBaseCommitAndMethod()
    {
        var seeded = LocalRepoSeed.Approved(_factory, _sandbox);
        var client = _factory.Authorized();

        var response = await client.PostAsJsonAsync($"/api/features/{seeded.FeatureId}/merge-locally", new { confirmed = false });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var body = (await response.Content.ReadFromJsonAsync<JsonObject>())!;
        Assert.Equal("Preview", body["outcome"]!.GetValue<string>());
        Assert.Equal("MergeLocallyPreview", body["confirmationReasons"]!.GetValue<string>());
        var preview = body["preview"]!;
        Assert.Equal(seeded.Copy, preview["repository"]!.GetValue<string>());
        Assert.Equal("feature/x", preview["featureBranch"]!.GetValue<string>());
        Assert.Equal("main", preview["baseBranch"]!.GetValue<string>());
        Assert.Equal(seeded.Tip, preview["reviewedCommit"]!.GetValue<string>());
        Assert.Equal("git merge --no-ff --no-edit", preview["method"]!.GetValue<string>());
        Assert.True(preview["completesFeature"]!.GetValue<bool>());
        Assert.Contains("completes the Feature", body["warning"]!.GetValue<string>());
        Assert.Equal("feature/x", _sandbox.Branch(seeded.Copy));
    }

    [Fact]
    public async Task ConfirmedMergeCreatesMergeCommitAndCompletes()
    {
        var seeded = LocalRepoSeed.Approved(_factory, _sandbox);
        var client = _factory.Authorized();

        var response = await client.PostAsJsonAsync($"/api/features/{seeded.FeatureId}/merge-locally", new { confirmed = true, expectedCommit = seeded.Tip });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Merged", (await response.Content.ReadFromJsonAsync<JsonObject>())!["outcome"]!.GetValue<string>());
        Assert.Equal(seeded.Tip, _sandbox.Must(seeded.Copy, "rev-parse", "main^2").Trim());
        var feature = _factory.WithDb(db => db.Features.Single(f => f.Id == seeded.FeatureId));
        Assert.Equal(FeatureStatus.Complete, feature.Status);
        Assert.Equal(LocalMergeStatus.Merged, feature.LocalMergeStatus);
    }

    [Fact]
    public async Task RefusedOutsideApprovalOrWithOpenRun()
    {
        var seeded = LocalRepoSeed.Approved(_factory, _sandbox);
        _factory.WithDb(db =>
        {
            db.Features.Single(f => f.Id == seeded.FeatureId).Status = FeatureStatus.Implementation;
            return db.SaveChanges();
        });

        var response = await _factory.Authorized().PostAsJsonAsync($"/api/features/{seeded.FeatureId}/merge-locally", new { confirmed = true, expectedCommit = seeded.Tip });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains("Approval", (await response.Content.ReadFromJsonAsync<JsonObject>())!["error"]!.GetValue<string>());
    }

    [Fact]
    public async Task RefusedForManagerOrigin()
    {
        var seeded = LocalRepoSeed.Approved(_factory, _sandbox);
        var operations = _factory.Services.GetRequiredService<FeatureOperations>();

        var result = await operations.MergeLocallyAsync(seeded.FeatureId, confirmed: true, seeded.Tip, new OperationContext(LogAuthor.Manager));

        Assert.Equal(OperationFailure.Forbidden, result.Failure);
        Assert.Equal(_sandbox.Head(seeded.Copy), seeded.Tip);
        Assert.Equal("feature/x", _sandbox.Branch(seeded.Copy));
    }

    [Fact]
    public async Task ConcurrentMergeRequestsSerialised()
    {
        var seeded = LocalRepoSeed.Approved(_factory, _sandbox);
        var client = _factory.Authorized();

        var responses = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ =>
            client.PostAsJsonAsync($"/api/features/{seeded.FeatureId}/merge-locally", new { confirmed = true, expectedCommit = seeded.Tip })));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
        var merges = _sandbox.Must(seeded.Copy, "rev-list", "--merges", "main").Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Single(merges);
    }

    [Fact]
    public async Task CardOffersMergeLocallyFromOneServiceFlag()
    {
        var ready = LocalRepoSeed.Approved(_factory, _sandbox);
        var unreviewed = LocalRepoSeed.Approved(_factory, _sandbox, reviewed: false);
        var client = _factory.Authorized();

        var cards = (await client.GetFromJsonAsync<JsonObject>("/api/board"))!["columns"]!.AsArray()
            .SelectMany(c => c!["cards"]!.AsArray()).ToDictionary(c => c!["id"]!.GetValue<Guid>());

        Assert.True(cards[ready.FeatureId]!["canMergeLocally"]!.GetValue<bool>());
        Assert.False(cards[unreviewed.FeatureId]!["canMergeLocally"]!.GetValue<bool>());
        Assert.Contains("has not been reviewed", cards[unreviewed.FeatureId]!["mergeLocallyReason"]!.GetValue<string>());
    }
}
