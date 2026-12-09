using DevCraft.Core.Domain;
using DevCraft.Core.Workflow;

using Harness = DevCraft.Core.Tests.EngineHarness;

namespace DevCraft.Core.Tests.Workflow;

/// <summary>WI-132 R3.1, R3.2, R3.7: when the implementation iteration starts and changes, and what records it.</summary>
public class IterationTests
{
    private static Feature Reload(DevCraft.Core.Data.DevCraftDbContext context, Guid id)
    {
        var feature = context.Features.Single(f => f.Id == id);
        context.Entry(feature).Reload();
        return feature;
    }

    [Fact]
    public void FirstImplementationIsIterationOne()
    {
        using var directory = new TestDirectory();
        using var context = directory.CreateContext();
        var (_, _, feature) = Seed.Feature(context, FeatureStatus.Research);
        var workflow = new FeatureWorkflow(context, new FakeClock());

        workflow.Advance(feature.Id, LogAuthor.Operator, "research done");
        Assert.Null(Reload(context, feature.Id).Iteration);
        workflow.Advance(feature.Id, LogAuthor.Operator, "planned");
        workflow.Advance(feature.Id, LogAuthor.Operator, "analysed");

        Assert.Equal(FeatureStatus.Implementation, Reload(context, feature.Id).Status);
        Assert.Equal(1, Reload(context, feature.Id).Iteration);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReturnToImplementationIncrements_LocalAndManager(bool manager)
    {
        using var directory = new TestDirectory();
        using var context = directory.CreateContext();
        var (_, _, feature) = Seed.Feature(context, FeatureStatus.Approval);
        feature.Iteration = 1;
        context.SaveChanges();

        var result = new FeatureWorkflow(context, new FakeClock()).ReturnToImplementation(feature.Id, "fix it", manager ? LogAuthor.Manager : LogAuthor.Operator);

        Assert.True(result.Ok);
        Assert.Equal(2, Reload(context, feature.Id).Iteration);
        var comment = context.FeatureLogs.Single(l => l.Content == "fix it");
        Assert.Equal(2, comment.Iteration); // the return instruction starts the iteration it opens
    }

    [Fact]
    public void RetryRestartBlockUnblockAndManualMoveDoNotIncrement()
    {
        using var directory = new TestDirectory();
        using var context = directory.CreateContext();
        var (_, _, feature) = Seed.Feature(context, FeatureStatus.Implementation);
        feature.Iteration = 2;
        context.SaveChanges();
        var workflow = new FeatureWorkflow(context, new FakeClock());

        workflow.Block(feature.Id, LogAuthor.Operator, "stuck");
        workflow.Unblock(feature.Id, "answer");
        workflow.Comment(feature.Id, LogAuthor.Operator, "retrying");
        workflow.ManualMove(feature.Id, FeatureStatus.Approval, pullRequestMerged: false, hasActiveRunOrRequest: false, confirmed: true);

        Assert.Equal(2, Reload(context, feature.Id).Iteration);
        Assert.All(context.FeatureLogs.Where(l => l.FeatureId == feature.Id).ToList(), l => Assert.Equal(2, l.Iteration));
    }

    [Fact]
    public async Task LogsAndRunsRecordCurrentIteration()
    {
        using var h = new Harness();
        h.AddAgent(FeatureStatus.Implementation);
        var feature = h.AddFeature(FeatureStatus.Implementation, AutomationLevel.Full);
        feature.Iteration = 3;
        h.Context.SaveChanges();

        await h.Engine().TickAsync();

        Assert.Equal(3, h.Context.AgentRuns.Single().Iteration);
        Assert.All(h.Context.FeatureLogs.Where(l => l.FeatureId == feature.Id).ToList(), l => Assert.Equal(3, l.Iteration));
    }

    [Fact]
    public void ReturnOnNullIterationStaysNull()
    {
        using var directory = new TestDirectory();
        using var context = directory.CreateContext();
        var (_, _, feature) = Seed.Feature(context, FeatureStatus.Approval);

        new FeatureWorkflow(context, new FakeClock()).ReturnToImplementation(feature.Id, "legacy return");

        Assert.Null(Reload(context, feature.Id).Iteration);
        Assert.Null(context.FeatureLogs.Single().Iteration);
    }
}
