using DevCraft.Core.Automation;
using DevCraft.Core.Domain;
using DevCraft.Core.Workflow;

namespace DevCraft.Core.Tests;

/// <summary>
/// WI-133 Phase 8 (R1.6, R6.2 to R6.5, PD8): a Claude Code wait marker that stood 5 minutes with no operator input on a
/// run that has not reported is a confirmed wait. The sanitized last message is saved, the session is stopped through
/// the normal stop sequence, and the run ends InputWait. Silence without a marker never triggers it.
/// </summary>
public class InputWaitLifecycleTests
{
    private const string Token = "sk-ant-api03-abcdefghijklmnopqrstuvwxyz0123456789";

    private static async Task<(Feature Feature, AgentRun Run, SessionIdentity Identity)> RunningAsync(EngineHarness h)
    {
        h.AddAgent(FeatureStatus.Discovery);
        h.AddAgent(FeatureStatus.Clarification);
        h.AddAgent(FeatureStatus.Blocked);
        var feature = h.AddFeature(FeatureStatus.Discovery, AutomationLevel.Gated);
        h.Context.Features.Single(f => f.Id == feature.Id).RunRequested = true;
        h.Context.SaveChanges();
        await h.Engine().TickAsync();
        var run = h.Context.AgentRuns.Single();
        return (feature, run, h.Launcher.Identities.Single(i => i.RunId == run.Id));
    }

    private static async Task TickAsync(EngineHarness h, TimeSpan? advance = null)
    {
        h.Clock.Advance(advance ?? TimeSpan.FromSeconds(30));
        await h.Engine().TickAsync();
    }

    private static AgentRun Reload(EngineHarness h, Guid id)
    {
        var run = h.Context.AgentRuns.Single(r => r.Id == id);
        h.Context.Entry(run).Reload();
        return run;
    }

    /// <summary>Marks the wait, lets the loop see it, then passes the grace.</summary>
    private static async Task ConfirmWaitAsync(EngineHarness h, Guid runId, string? last = null)
    {
        h.Launcher.Waiting.Add(runId);
        if (last is not null)
        {
            h.Launcher.LastMessages[runId] = last;
        }

        await TickAsync(h);
        await TickAsync(h, AutomationEngine.InputWaitGrace);
        await TickAsync(h);
    }

    [Fact]
    public async Task InputWait_StepAgent_SavesSanitizedLastMessage_StopsSafely_BlocksFeature()
    {
        using var h = new EngineHarness();
        h.Options.ApiToken = "devcraft-api-token-value-42";
        var (feature, run, _) = await RunningAsync(h);

        await ConfirmWaitAsync(h, run.Id, $"Which database should I use, A or B? My key is {Token}, DevCraft's is {h.Options.ApiToken}");

        var ended = Reload(h, run.Id);
        Assert.Equal(AgentRunEndReason.InputWait, ended.EndReason);
        Assert.Single(h.Launcher.CallsOf("RequestStop"));
        Assert.Equal(FeatureStatus.Blocked, h.Context.Features.Single(f => f.Id == feature.Id).Status);
        var block = h.Context.FeatureLogs.Single(l => l.Type == LogType.Block);
        Assert.StartsWith("The agent stopped at its prompt without reporting. Its last message, sanitized:", block.Content);
        Assert.Contains("Which database should I use", block.Content);
        Assert.DoesNotContain(Token, block.Content);
        Assert.DoesNotContain(h.Options.ApiToken, block.Content);
        Assert.DoesNotContain("question", block.Content!.Split("sanitized:")[0], StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task WaitMarker_WithinGrace_NotStopped()
    {
        using var h = new EngineHarness();
        var (_, run, _) = await RunningAsync(h);
        h.Launcher.Waiting.Add(run.Id);

        await TickAsync(h);
        await TickAsync(h, AutomationEngine.InputWaitGrace - TimeSpan.FromMinutes(1));

        Assert.Empty(h.Launcher.CallsOf("RequestStop"));
        Assert.Null(Reload(h, run.Id).EndedAt);
    }

    /// <summary>R1.6: operator input clears the marker, and the grace starts again from the next marker.</summary>
    [Fact]
    public async Task WaitMarker_ClearedByOperatorInput_WithinGrace_NotStopped()
    {
        using var h = new EngineHarness();
        var (_, run, _) = await RunningAsync(h);
        h.Launcher.Waiting.Add(run.Id);
        await TickAsync(h);
        await TickAsync(h, TimeSpan.FromMinutes(4));

        h.Launcher.Waiting.Remove(run.Id);
        await TickAsync(h);
        h.Launcher.Waiting.Add(run.Id);
        await TickAsync(h, TimeSpan.FromMinutes(4));

        Assert.Empty(h.Launcher.CallsOf("RequestStop"));
        Assert.Null(Reload(h, run.Id).EndedAt);
    }

    /// <summary>
    /// PR #11 review 3: the operator replies and the agent goes idle again between two ticks, so the loop never sees the
    /// marker missing. The new marker's write time restarts the grace.
    /// </summary>
    [Fact]
    public async Task WaitMarker_RewrittenBetweenTicks_GraceRestarts()
    {
        using var h = new EngineHarness();
        var (_, run, _) = await RunningAsync(h);
        h.Launcher.Waiting.Add(run.Id);
        h.Launcher.WaitTimes[run.Id] = h.Clock.UtcNow;
        await TickAsync(h);
        await TickAsync(h, TimeSpan.FromMinutes(4));

        h.Launcher.WaitTimes[run.Id] = h.Clock.UtcNow;
        await TickAsync(h, TimeSpan.FromMinutes(2));

        Assert.Empty(h.Launcher.CallsOf("RequestStop"));
        Assert.Null(Reload(h, run.Id).EndedAt);

        await TickAsync(h, AutomationEngine.InputWaitGrace);
        await TickAsync(h);
        Assert.Equal(AgentRunEndReason.InputWait, Reload(h, run.Id).EndReason);
    }

    [Fact]
    public async Task InputWait_Resolver_Escalates_FeatureStaysBlocked()
    {
        using var h = new EngineHarness();
        h.AddAgent(FeatureStatus.Blocked);
        var feature = h.AddFeature(FeatureStatus.Research, AutomationLevel.Full);
        new FeatureWorkflow(h.Context, h.Clock).Block(feature.Id, LogAuthor.Operator, "stuck");
        await TickAsync(h);
        var resolver = h.Context.AgentRuns.Single(r => r.Kind == AgentRunKind.Blocked);

        await ConfirmWaitAsync(h, resolver.Id, "Should I pick A?");

        Assert.Equal(AgentRunEndReason.InputWait, Reload(h, resolver.Id).EndReason);
        Assert.Equal(FeatureStatus.Blocked, h.Context.Features.Single(f => f.Id == feature.Id).Status);
        Assert.Single(h.Context.FeatureLogs.Where(l => l.Type == LogType.Block).ToList());
        Assert.Contains(h.Context.FeatureLogs.ToList(), l => l.Type == LogType.Comment
                                                             && l.Content!.Contains("Should I pick A?") && l.Content.Contains(RunMessages.ResolverAction));
    }

    [Fact]
    public async Task InputWait_Review_RecordsComment_NeverBlocks()
    {
        using var h = new EngineHarness();
        var approval = h.AddFeature(FeatureStatus.Approval, AutomationLevel.None);
        h.Context.Features.Single(f => f.Id == approval.Id).PullRequestUrl = "https://github.com/o/r/pull/9";
        h.Context.Features.Single(f => f.Id == approval.Id).StatusChangedAt = h.Clock.UtcNow;
        h.Context.ReviewAgents.Add(new ReviewAgent { Name = "Security", System = h.System, Model = h.Model, Active = true });
        h.Context.SaveChanges();
        await h.PollAsync(approval);
        await TickAsync(h);
        var review = h.Context.AgentRuns.Single(r => r.Kind == AgentRunKind.Review);

        await ConfirmWaitAsync(h, review.Id, "Is this approved?");

        Assert.Equal(AgentRunEndReason.InputWait, Reload(h, review.Id).EndReason);
        Assert.Equal(FeatureStatus.Approval, h.Context.Features.Single(f => f.Id == approval.Id).Status);
        Assert.Empty(h.Context.FeatureLogs.Where(l => l.Type == LogType.Block).ToList());
        Assert.Contains(h.Context.FeatureLogs.ToList(), l => l.Type == LogType.Comment && l.Content!.Contains("Is this approved?"));
    }

    [Fact]
    public async Task MissingSignal_FallsBackToTimeout_TimeoutOnly()
    {
        using var h = new EngineHarness();
        var (_, run, _) = await RunningAsync(h);

        await TickAsync(h, h.Options.AgentTimeout + TimeSpan.FromMinutes(1));
        await TickAsync(h);

        Assert.Equal(AgentRunEndReason.Timeout, Reload(h, run.Id).EndReason);
        Assert.DoesNotContain(h.Context.FeatureLogs.ToList(), l => l.Content!.Contains("last message"));
    }

    /// <summary>Claude Code's StopFailure (a provider API failure) fires no wait hook, so only the timeout ends the run.</summary>
    [Fact]
    public async Task ProviderApiFailure_NoWaitMarker_TimeoutOnly()
    {
        using var h = new EngineHarness();
        var (_, run, _) = await RunningAsync(h);
        h.Launcher.LastMessages[run.Id] = "API Error: 529 overloaded";

        await TickAsync(h, AutomationEngine.InputWaitGrace * 3);
        Assert.Null(Reload(h, run.Id).EndedAt);
        await TickAsync(h, h.Options.AgentTimeout);
        await TickAsync(h);

        Assert.Equal(AgentRunEndReason.Timeout, Reload(h, run.Id).EndReason);
    }

    [Fact]
    public async Task QuietLongBuild_NoMarker_NotStopped()
    {
        using var h = new EngineHarness();
        var (_, run, _) = await RunningAsync(h);

        for (var i = 0; i < 6; i++)
        {
            await TickAsync(h, TimeSpan.FromMinutes(9));
        }

        Assert.Empty(h.Launcher.CallsOf("RequestStop"));
        Assert.Null(Reload(h, run.Id).EndedAt);
    }

    [Fact]
    public async Task ReportBeforeWaitMarker_ReportWins()
    {
        using var h = new EngineHarness();
        var (feature, run, _) = await RunningAsync(h);
        Assert.True(new AgentRunReporter(h.Context, h.Clock).Complete(run.Id, "done").Ok);

        await ConfirmWaitAsync(h, run.Id, "anything else?");

        var ended = Reload(h, run.Id);
        Assert.Equal((AgentRunOutcome.Completed, AgentRunEndReason.Report), (ended.Outcome!.Value, ended.EndReason!.Value));
        Assert.Equal(FeatureStatus.Clarification, h.Context.Features.Single(f => f.Id == feature.Id).Status);
        Assert.DoesNotContain(h.Context.FeatureLogs.ToList(), l => l.Content!.Contains("last message"));
    }

    [Fact]
    public async Task InputWait_DirtyCopy_ChangesKept()
    {
        using var h = new EngineHarness();
        var (_, run, _) = await RunningAsync(h);
        h.Git.Dirty.Add(run.WorkingDirectory!);

        await ConfirmWaitAsync(h, run.Id, "A or B?");

        Assert.Equal(AgentRunEndReason.InputWait, Reload(h, run.Id).EndReason);
        Assert.Empty(h.Git.Resets);
        Assert.Contains(run.WorkingDirectory!, h.Git.Dirty);
    }

    [Fact]
    public async Task InputWait_MarkersRemovedOnClose()
    {
        using var h = new EngineHarness();
        var (_, run, _) = await RunningAsync(h);

        await ConfirmWaitAsync(h, run.Id, "A or B?");

        Assert.NotNull(Reload(h, run.Id).EndedAt);
        Assert.Equal([run.Id], h.Launcher.WaitCleared);
        Assert.DoesNotContain(run.Id, h.Launcher.Waiting);
        Assert.False(h.Launcher.LastMessages.ContainsKey(run.Id));
    }

    [Fact]
    public void InputWait_MapsToFailedOutcome()
    {
        Assert.Equal(AgentRunOutcome.Failed, AutomationEngine.OutcomeFor(new AgentRun { EndReason = AgentRunEndReason.InputWait }));
    }
}
