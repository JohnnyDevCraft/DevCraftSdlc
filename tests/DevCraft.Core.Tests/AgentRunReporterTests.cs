using DevCraft.Core.Automation;
using DevCraft.Core.Domain;
using DevCraft.Core.Workflow;

using Harness = DevCraft.Core.Tests.EngineHarness;

namespace DevCraft.Core.Tests;

/// <summary>
/// Report guards (WI-133 R1.7, R2.1, R3.4): a stale, delayed, duplicate or wrong-kind report never moves the wrong stage,
/// and a rejected unblock leaves no comment that reads as accepted.
/// </summary>
public class AgentRunReporterTests
{
    private const string Resolution = "Resolved: the answer is in the Research document.";

    /// <summary>A Full-level Research Feature blocked once, with its resolver started by the loop.</summary>
    private static async Task<(Feature Feature, AgentRun Resolver)> ResolverAsync(Harness h)
    {
        h.AddAgent(FeatureStatus.Blocked);
        var feature = h.AddFeature(FeatureStatus.Research, AutomationLevel.Full);
        new FeatureWorkflow(h.Context, h.Clock).Block(feature.Id, LogAuthor.Operator, "stuck");
        await h.Engine().TickAsync();
        return (feature, h.Context.AgentRuns.Single(r => r.Kind == AgentRunKind.Blocked));
    }

    private static Feature Reload(Harness h, Guid featureId)
    {
        var feature = h.Context.Features.Single(f => f.Id == featureId);
        h.Context.Entry(feature).Reload();
        return feature;
    }

    [Fact]
    public async Task Unblock_ForOlderBlock_ChangesNothing_AndWritesNoResolutionComment()
    {
        using var h = new Harness();
        var (feature, resolver) = await ResolverAsync(h);
        var workflow = new FeatureWorkflow(h.Context, h.Clock);
        h.Clock.Advance(TimeSpan.FromMinutes(1));
        workflow.Unblock(feature.Id, null);
        h.Clock.Advance(TimeSpan.FromMinutes(1));
        workflow.Block(feature.Id, LogAuthor.Operator, "a newer block");

        var result = new AgentRunReporter(h.Context, h.Clock).Unblock(resolver.Id, Resolution);

        Assert.False(result.Ok);
        Assert.Equal(FeatureStatus.Blocked, Reload(h, feature.Id).Status);
        Assert.DoesNotContain(h.Context.FeatureLogs.ToList(), l => l.Content == Resolution);
        Assert.Contains(h.Context.FeatureLogs.ToList(), l => l.Content!.Contains("late report", StringComparison.Ordinal));
        Assert.True(h.Context.AgentRuns.Single(r => r.Id == resolver.Id).Reported);
    }

    [Fact]
    public async Task Unblock_WhenFeatureNoLongerBlocked_IsIgnoredAsLateReport()
    {
        using var h = new Harness();
        var (feature, resolver) = await ResolverAsync(h);
        new FeatureWorkflow(h.Context, h.Clock).Unblock(feature.Id, "operator answered", LogAuthor.Operator);

        var result = new AgentRunReporter(h.Context, h.Clock).Unblock(resolver.Id, Resolution);

        Assert.False(result.Ok);
        Assert.Equal(FeatureStatus.Research, Reload(h, feature.Id).Status);
        Assert.DoesNotContain(h.Context.FeatureLogs.ToList(), l => l.Content == Resolution);
        Assert.Contains(h.Context.FeatureLogs.ToList(), l => l.Content!.Contains("late report", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Unblock_CurrentBlock_WritesResolutionThenUnblocks()
    {
        using var h = new Harness();
        var (feature, resolver) = await ResolverAsync(h);

        var result = new AgentRunReporter(h.Context, h.Clock).Unblock(resolver.Id, Resolution);

        Assert.True(result.Ok, result.Error);
        Assert.Equal(FeatureStatus.Research, Reload(h, feature.Id).Status);
        Assert.Single(h.Context.FeatureLogs.ToList(), l => l.Content == Resolution);
    }

    [Fact]
    public async Task DuplicateUnblockFromSameRun_IsRejected()
    {
        using var h = new Harness();
        var (_, resolver) = await ResolverAsync(h);
        var reporter = new AgentRunReporter(h.Context, h.Clock);
        Assert.True(reporter.Unblock(resolver.Id, Resolution).Ok);

        var second = reporter.Unblock(resolver.Id, Resolution);

        Assert.False(second.Ok);
        Assert.Equal("This run has already reported.", second.Error);
        Assert.Single(h.Context.FeatureLogs.ToList(), l => l.Content == Resolution);
    }

    /// <summary>WI-133 R5.5, PD10: an agent's Unblock never resets the attempt count.</summary>
    [Fact]
    public async Task AgentUnblock_DoesNotResetCount()
    {
        using var h = new Harness();
        var (feature, resolver) = await ResolverAsync(h);
        Assert.Equal(1, Reload(h, feature.Id).ResolutionAttempts);

        Assert.True(new AgentRunReporter(h.Context, h.Clock).Unblock(resolver.Id, Resolution).Ok);

        Assert.Equal(1, Reload(h, feature.Id).ResolutionAttempts);
    }

    [Fact]
    public async Task Block_FromBlockedRun_IsRejected()
    {
        using var h = new Harness();
        var (_, resolver) = await ResolverAsync(h);

        var result = new AgentRunReporter(h.Context, h.Clock).Block(resolver.Id, "blocking again");

        Assert.False(result.Ok);
        Assert.Equal("This call is not valid for a Blocked run.", result.Error);
        Assert.False(h.Context.AgentRuns.Single(r => r.Id == resolver.Id).Reported);
    }
}
