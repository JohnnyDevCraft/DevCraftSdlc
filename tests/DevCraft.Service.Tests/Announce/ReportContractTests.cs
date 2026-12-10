using System.Net;
using System.Net.Http.Json;
using DevCraft.Core.Domain;

namespace DevCraft.Service.Tests.Announce;

/// <summary>The optional announce field on every outcome route (WI-140 R1.1, R1.2): clients that omit it work as before.</summary>
[Collection("Service")]
public class ReportContractTests(ServiceFactory factory) : IClassFixture<ServiceFactory>
{
    private readonly HttpClient _client = factory.Authorized();

    /// <summary>Seeds the run the route needs and returns the path and a body without announce.</summary>
    private (string Path, Dictionary<string, object?> Body, AnnounceSeed.Seeded Seeded) Route(string route)
    {
        AnnounceSeed.Seeded seeded;
        Dictionary<string, object?> body;
        switch (route)
        {
            case "complete":
                seeded = AnnounceSeed.FeatureRun(factory, FeatureStatus.Planning, AgentRunKind.StepAgent);
                body = new() { ["comment"] = "Tasks written." };
                break;
            case "complete-implementation":
                seeded = AnnounceSeed.FeatureRun(factory, FeatureStatus.Implementation, AgentRunKind.StepAgent);
                body = new() { ["prTitle"] = "[WI-1] - Add login", ["prDescription"] = "## Summary", ["branch"] = "feature/x" };
                break;
            case "block":
                seeded = AnnounceSeed.FeatureRun(factory, FeatureStatus.Planning, AgentRunKind.StepAgent);
                body = new() { ["comment"] = "Which database?" };
                break;
            case "comment":
                seeded = AnnounceSeed.FeatureRun(factory, FeatureStatus.Approval, AgentRunKind.Review);
                body = new() { ["comment"] = "No findings." };
                break;
            case "unblock":
                seeded = AnnounceSeed.FeatureRun(factory, FeatureStatus.Blocked, AgentRunKind.Blocked);
                body = new() { ["comment"] = "Use SQLite, as the Spec says." };
                break;
            case "work-init":
                seeded = AnnounceSeed.WorkItemRun(factory, AgentRunKind.WorkInit);
                body = new()
                {
                    ["description"] = "Fix the crash.",
                    ["projects"] = new[] { new { projectId = seeded.ProjectId, writes = true } },
                    ["features"] = new[] { new { projectId = seeded.ProjectId, name = "Fix crash" } },
                };
                break;
            case "import":
                seeded = AnnounceSeed.WorkItemRun(factory, AgentRunKind.Import);
                body = new() { ["title"] = "Crash on save" };
                break;
            case "fail":
                seeded = AnnounceSeed.WorkItemRun(factory, AgentRunKind.WorkInit);
                body = new() { ["reason"] = "The tracker could not be read." };
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(route));
        }

        return ($"/api/runs/{seeded.RunId}/{route}", body, seeded);
    }

    private bool Reported(Guid runId) => factory.WithDb(db => db.AgentRuns.Single(r => r.Id == runId).Reported);

    [Fact]
    public async Task Complete_WithoutAnnounce_BehavesAsBefore()
    {
        var (path, body, seeded) = Route("complete");

        var response = await _client.PostAsJsonAsync(path, body);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(FeatureStatus.Analysis, factory.WithDb(db => db.Features.Single(f => f.Id == seeded.FeatureId).Status));
        Assert.True(Reported(seeded.RunId));
    }

    [Theory]
    [InlineData("complete")]
    [InlineData("complete-implementation")]
    [InlineData("block")]
    [InlineData("comment")]
    [InlineData("unblock")]
    [InlineData("work-init")]
    [InlineData("import")]
    [InlineData("fail")]
    public async Task EveryOutcomeRoute_AcceptsAnnounce(string route)
    {
        var (path, body, seeded) = Route(route);
        body["announce"] = "I found two potential risks.";

        var response = await _client.PostAsJsonAsync(path, body);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(Reported(seeded.RunId));
    }

    [Fact]
    public async Task WhitespaceAnnounce_TreatedAsAbsent()
    {
        var (path, body, seeded) = Route("block");
        body["announce"] = "   ";

        var response = await _client.PostAsJsonAsync(path, body);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(FeatureStatus.Blocked, factory.WithDb(db => db.Features.Single(f => f.Id == seeded.FeatureId).Status));
    }
}
