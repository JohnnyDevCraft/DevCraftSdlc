using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using DevCraft.Core.Tests;

namespace DevCraft.Service.Tests.LocalGit;

/// <summary>TEST-117 (WI-143 TASK-059): Complete on an unmerged local-only Feature warns with the local reason, not the PR one.</summary>
[Collection("Service")]
public sealed class CompleteLocalOnlyTests : IClassFixture<ServiceFactory>, IDisposable
{
    private readonly ServiceFactory _factory;
    private readonly GitSandbox _sandbox = new();

    public CompleteLocalOnlyTests(ServiceFactory factory)
    {
        _factory = factory;
        _factory.CreateClient().Dispose();
    }

    public void Dispose() => _sandbox.Dispose();

    [Fact]
    public async Task UnmergedBranchWarnsWithLocalReason()
    {
        var seeded = LocalRepoSeed.Approved(_factory, _sandbox);

        var response = await _factory.Authorized().PostAsJsonAsync($"/api/features/{seeded.FeatureId}/complete", new { confirmed = false });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var warning = (await response.Content.ReadFromJsonAsync<JsonObject>())!["warning"]!.GetValue<string>();
        Assert.Contains("not merged into the base in its local-only repository", warning);
        Assert.DoesNotContain("pull request", warning, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ManuallyMergedBranchCompletesWithoutWarning()
    {
        var seeded = LocalRepoSeed.Approved(_factory, _sandbox);
        _sandbox.Must(seeded.Copy, "checkout", "main");
        _sandbox.Must(seeded.Copy, "merge", "--no-ff", "--no-edit", "feature/x");

        var response = await _factory.Authorized().PostAsJsonAsync($"/api/features/{seeded.FeatureId}/complete", new { confirmed = false });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
