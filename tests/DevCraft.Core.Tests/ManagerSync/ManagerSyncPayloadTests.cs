using DevCraft.Core.Domain;
using DevCraft.Core.ManagerSync;
using DevCraft.Core.Workflow;

namespace DevCraft.Core.Tests.ManagerSync;

/// <summary>WI-132 TEST-144, R6.2, TASK-133: resolution and iteration never reach DevCraft Manager.</summary>
public class ManagerSyncPayloadTests
{
    [Fact]
    public void ResolveReopenAndIterationDoNotChangePayloadOrHash()
    {
        using var directory = new TestDirectory();
        using var context = directory.CreateContext();
        var clock = new FakeClock();
        var (_, _, feature) = Seed.Feature(context, FeatureStatus.Implementation);
        var workflow = new FeatureWorkflow(context, clock);
        workflow.Comment(feature.Id, LogAuthor.Operator, "finding");
        var log = context.FeatureLogs.Single(l => l.FeatureId == feature.Id);
        var mapper = ManagerSyncGraph.Mapper();
        string Hashes() => ManagerSyncCanonicalJson.Hash(mapper.Map(log)) + "|" + ManagerSyncCanonicalJson.Hash(mapper.Map(feature));
        var before = Hashes();

        workflow.Resolve(feature.Id, log.Id, LogResolution.Operator, null, "fixed");
        var resolved = Hashes();
        workflow.Reopen(feature.Id, log.Id, LogResolution.Operator);
        var reopened = Hashes();
        feature.Iteration = 7;
        log.Iteration = 7;
        context.SaveChanges();

        Assert.Equal([before, before, before], new[] { resolved, reopened, Hashes() });
    }
}
