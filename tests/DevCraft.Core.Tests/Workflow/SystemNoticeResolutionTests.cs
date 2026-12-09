using DevCraft.Core.Automation;
using DevCraft.Core.Domain;
using DevCraft.Core.Workflow;

using Harness = DevCraft.Core.Tests.EngineHarness;

namespace DevCraft.Core.Tests.Workflow;

/// <summary>
/// WI-132 D1, A4, R3.5: DevCraft's own Comment notices are resolved when written, by the call site; every real entry,
/// and every Block, stays unresolved.
/// </summary>
public class SystemNoticeResolutionTests
{
    [Fact]
    public void SystemResolvedOnABlockThrows()
    {
        using var directory = new TestDirectory();
        using var context = directory.CreateContext();
        var (_, _, feature) = Seed.Feature(context);

        Assert.Throws<ArgumentException>(() =>
            new FeatureWorkflow(context, new FakeClock()).AddLog(feature, LogType.Block, feature.Status, "x", LogAuthor.Operator, systemResolved: true));
    }

    [Fact]
    public void RealEntriesStayUnresolved()
    {
        using var directory = new TestDirectory();
        using var context = directory.CreateContext();
        var (_, _, feature) = Seed.Feature(context, FeatureStatus.Research);
        var workflow = new FeatureWorkflow(context, new FakeClock());

        workflow.Comment(feature.Id, LogAuthor.Operator, "operator note");
        workflow.Comment(feature.Id, new LogAuthor(ProcessId: "4242") { RunId = Guid.NewGuid() }, "agent note");
        workflow.Comment(feature.Id, LogAuthor.Manager, "manager note");
        workflow.Block(feature.Id, LogAuthor.Operator, "a block");

        Assert.All(context.FeatureLogs.ToList(), l => Assert.Null(l.ResolvedAt));
    }

    [Fact]
    public void CancelNoticeIsResolvedByDevCraft()
    {
        using var directory = new TestDirectory();
        using var context = directory.CreateContext();
        var clock = new FakeClock();
        var (_, _, feature) = Seed.Feature(context, FeatureStatus.Research);

        new FeatureWorkflow(context, clock).Cancel(feature.Id);

        var notice = context.FeatureLogs.Single(l => l.Content == "Canceled by the operator.");
        Assert.Equal(clock.UtcNow, notice.ResolvedAt);
        Assert.Equal(LogResolution.DevCraft, notice.ResolvedBy);
        Assert.False(string.IsNullOrWhiteSpace(notice.ResolutionNote));
    }

    [Fact]
    public async Task LateReportNoticeIsResolved()
    {
        using var h = new Harness();
        h.AddAgent(FeatureStatus.Research);
        var feature = h.AddFeature(FeatureStatus.Research, AutomationLevel.Full);
        await h.Engine().TickAsync();
        var run = h.Context.AgentRuns.Single();
        new FeatureWorkflow(h.Context, h.Clock).Block(feature.Id, LogAuthor.Operator, "operator blocked it");

        new AgentRunReporter(h.Context, h.Clock).Complete(run.Id, "done");

        var notice = h.Context.FeatureLogs.AsEnumerable().Single(l => l.Content!.Contains("late report", StringComparison.Ordinal));
        Assert.Equal(LogResolution.DevCraft, notice.ResolvedBy);
        Assert.Null(h.Context.FeatureLogs.Single(l => l.Content == "operator blocked it").ResolvedAt);
    }

    [Fact]
    public async Task ImplementationFinishedCommentIsResolved()
    {
        using var h = new Harness();
        h.AddAgent(FeatureStatus.Implementation);
        h.AddFeature(FeatureStatus.Implementation, AutomationLevel.Full);
        await h.Engine().TickAsync();

        new AgentRunReporter(h.Context, h.Clock).CompleteImplementation(h.Context.AgentRuns.Single().Id, "[WI-1] - Core", "Body", null);

        var notice = h.Context.FeatureLogs.AsEnumerable().Single(l => l.Content!.StartsWith("Implementation finished.", StringComparison.Ordinal));
        Assert.Equal(LogResolution.DevCraft, notice.ResolvedBy);
    }

    [Fact]
    public async Task EscalationNoticeIsResolved()
    {
        using var h = new Harness();
        h.Options.MaxBlockResolutionAttempts = 0;
        h.AddAgent(FeatureStatus.Blocked);
        var feature = h.AddFeature(FeatureStatus.Research, AutomationLevel.Full);
        new FeatureWorkflow(h.Context, h.Clock).Block(feature.Id, LogAuthor.Operator, "stuck");

        await h.Engine().TickAsync();

        var escalation = h.Context.FeatureLogs.AsEnumerable().Single(l => l.Content!.StartsWith("Automatic resolution stopped", StringComparison.Ordinal));
        Assert.Equal(LogResolution.DevCraft, escalation.ResolvedBy);
        Assert.Null(h.Context.FeatureLogs.Single(l => l.Type == LogType.Block).ResolvedAt);
    }
}
