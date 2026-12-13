using System.Net;
using System.Net.Http.Json;
using DevCraft.Core.Domain;

namespace DevCraft.Service.Tests.AutoMerge;

/// <summary>TEST-201 (WI-145 R8): the review report over HTTP.</summary>
[Collection("Service")]
public sealed class ReviewReportApiTests(ServiceFactory factory) : IClassFixture<ServiceFactory>
{
    private const string Head = "1111111111111111111111111111111111111111";

    private static int _number = 9000;

    private Guid Seed() => factory.WithDb(db =>
    {
        var system = new AgentSystem { Name = "S" + Guid.NewGuid().ToString("N"), Executable = "x", Arguments = "" };
        var agent = new ReviewAgent { Name = "Security " + Guid.NewGuid().ToString("N"), System = system, Model = new AgentSystemModel { Name = "m", Value = "m", AgentSystem = system } };
        var feature = new Feature
        {
            Name = "Login", Status = FeatureStatus.Approval, StatusChangedAt = DateTime.UtcNow.AddMinutes(-5),
            Project = new Project { Name = "Api" + Guid.NewGuid().ToString("N"), RemoteRepoUrl = "" }, WorkItem = new WorkItem { Name = "W", Number = Interlocked.Increment(ref _number) },
        };
        db.AddRange(agent, feature);
        db.SaveChanges();
        var run = new AgentRun
        {
            Kind = AgentRunKind.Review, FeatureId = feature.Id, ReviewAgentId = agent.Id, Status = FeatureStatus.Approval,
            StartedAt = DateTime.UtcNow, ReviewedCommit = Head,
        };
        db.AgentRuns.Add(run);
        db.SaveChanges();
        return run.Id;
    });

    private Task<HttpResponseMessage> Post(Guid run, object body) => factory.Authorized().PostAsJsonAsync($"/api/runs/{run}/review", body);

    [Fact]
    public async Task AVerdictIsStoredAndASecondReportIsRefused()
    {
        var run = Seed();
        var body = new { verdict = "blocking", commit = Head, comment = "A token is logged.", announce = "I found one problem." };

        Assert.Equal(HttpStatusCode.OK, (await Post(run, body)).StatusCode);

        var stored = factory.WithDb(db => db.AgentRuns.Single(r => r.Id == run));
        Assert.Equal(ReviewVerdict.Blocking, stored.ReviewVerdict);
        Assert.Equal(AgentRunOutcome.Completed, stored.Outcome);
        Assert.False((await Post(run, body)).IsSuccessStatusCode);
    }

    [Fact]
    public async Task ABadVerdictLeavesTheRunOpen()
    {
        var run = Seed();

        var response = await Post(run, new { verdict = "ok", commit = Head, comment = "Fine." });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains("approved", await response.Content.ReadAsStringAsync());
        Assert.False(factory.WithDb(db => db.AgentRuns.Single(r => r.Id == run).Reported));
    }

    [Fact]
    public async Task TheReviewCallNeedsTheToken()
    {
        var response = await factory.CreateClient().PostAsJsonAsync($"/api/runs/{Guid.NewGuid()}/review", new { verdict = "approved" });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
