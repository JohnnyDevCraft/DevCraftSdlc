using System.Net.Http.Json;
using System.Text.Json.Nodes;
using DevCraft.Core.Domain;
using DevCraft.Core.FeatureReads;
using DevCraft.Core.Workflow;

namespace DevCraft.Service.Tests.FeatureReads;

/// <summary>Each log index filter selects exactly the matching entries (WI-8 TEST-210).</summary>
[Collection("Service")]
public sealed class LogIndexFilterApiTests : IClassFixture<ServiceFactory>
{
    private readonly ServiceFactory _factory;

    public LogIndexFilterApiTests(ServiceFactory factory)
    {
        _factory = factory;
        _factory.CreateClient().Dispose();
    }

    private sealed record Seeded(Guid FeatureId, Guid Operator, Guid Agent, Guid Review, Guid Manager, Guid Block, Guid Start);

    private Seeded Seed()
    {
        var featureId = FeatureSeed.Feature(_factory);
        return _factory.WithDb(db =>
        {
            var system = new AgentSystem { Name = "Sys " + Guid.NewGuid().ToString("N")[..6], Executable = "claude" };
            var model = new AgentSystemModel { Name = "opus", Value = "opus", AgentSystem = system };
            var agent = new Agent { Name = "Implementer", System = system, Model = model, Status = FeatureStatus.Implementation };
            var review = new ReviewAgent { Name = "Reviewer", System = system, Model = model };
            db.Agents.Add(agent);
            db.ReviewAgents.Add(review);
            FeatureLog Entry(int minute, LogType type, FeatureStatus status, Action<FeatureLog>? arrange = null)
            {
                var log = new FeatureLog { FeatureId = featureId, Type = type, Status = status, Content = $"entry {minute}", LogDate = FeatureSeed.Base.AddMinutes(minute) };
                arrange?.Invoke(log);
                db.FeatureLogs.Add(log);
                return log;
            }

            var start = Entry(0, LogType.Start, FeatureStatus.Implementation, l => l.Agent = agent);
            var agentLog = Entry(1, LogType.Comment, FeatureStatus.Implementation, l => l.Agent = agent);
            var reviewLog = Entry(2, LogType.Comment, FeatureStatus.Approval, l => l.ReviewAgent = review);
            var operatorLog = Entry(3, LogType.Comment, FeatureStatus.Approval);
            var managerLog = Entry(4, LogType.Comment, FeatureStatus.Approval, l => l.Origin = LogAuthor.ManagerOrigin);
            var block = Entry(5, LogType.Block, FeatureStatus.Implementation, l => l.Agent = agent);
            db.SaveChanges();
            return new Seeded(featureId, operatorLog.Id, agentLog.Id, reviewLog.Id, managerLog.Id, block.Id, start.Id);
        });
    }

    private async Task<List<Guid>> Ids(Guid featureId, string query)
    {
        var page = (await _factory.Authorized().GetFromJsonAsync<JsonObject>(FeatureReadRoutes.Logs(featureId) + "?" + query))!;
        return page["items"]!.AsArray().Select(i => i!["id"]!.GetValue<Guid>()).ToList();
    }

    [Fact]
    public async Task TypeSelectsThatType()
    {
        var s = Seed();
        Assert.Equal([s.Block], await Ids(s.FeatureId, "type=Block"));
    }

    [Fact]
    public async Task StatusSelectsThatStatus()
    {
        var s = Seed();
        Assert.Equal([s.Manager, s.Operator, s.Review], await Ids(s.FeatureId, "status=Approval"));
    }

    [Fact]
    public async Task OperatorAuthorSelectsEntriesWithNoAgentAndNoRemoteOrigin()
    {
        var s = Seed();
        Assert.Equal([s.Operator], await Ids(s.FeatureId, "author=operator"));
    }

    [Fact]
    public async Task AgentAuthorSelectsStepAgentEntries()
    {
        var s = Seed();
        Assert.Equal([s.Block, s.Agent, s.Start], await Ids(s.FeatureId, "author=agent"));
    }

    [Fact]
    public async Task ReviewAuthorSelectsReviewAgentEntries()
    {
        var s = Seed();
        Assert.Equal([s.Review], await Ids(s.FeatureId, "author=review"));
    }

    [Fact]
    public async Task ManagerAuthorSelectsRemoteEntries()
    {
        var s = Seed();
        Assert.Equal([s.Manager], await Ids(s.FeatureId, "author=manager"));
    }

    [Fact]
    public async Task OriginSelectsThatOrigin()
    {
        var s = Seed();
        Assert.Equal([s.Manager], await Ids(s.FeatureId, "origin=Manager"));
    }

    [Fact]
    public async Task AfterALogIdSelectsLaterEntries()
    {
        var s = Seed();
        Assert.Equal([s.Block, s.Manager], await Ids(s.FeatureId, "after=" + s.Operator));
    }

    [Fact]
    public async Task BeforeALogIdSelectsEarlierEntries()
    {
        var s = Seed();
        Assert.Equal([s.Agent, s.Start], await Ids(s.FeatureId, "before=" + s.Review));
    }

    [Fact]
    public async Task AfterADateSelectsLaterEntries()
    {
        var s = Seed();
        Assert.Equal([s.Block], await Ids(s.FeatureId, "after=" + Uri.EscapeDataString(FeatureSeed.Base.AddMinutes(4).AddSeconds(30).ToString("O"))));
    }

    [Fact]
    public async Task BeforeADateSelectsEarlierEntries()
    {
        var s = Seed();
        Assert.Equal([s.Start], await Ids(s.FeatureId, "before=" + Uri.EscapeDataString(FeatureSeed.Base.AddSeconds(30).ToString("O"))));
    }

    [Fact]
    public async Task AscendingOrderStartsWithTheOldest()
    {
        var s = Seed();
        Assert.Equal(s.Start, (await Ids(s.FeatureId, "order=asc"))[0]);
    }
}
