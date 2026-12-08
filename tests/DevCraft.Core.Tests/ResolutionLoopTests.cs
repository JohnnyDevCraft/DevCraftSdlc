using DevCraft.Core.Automation;
using DevCraft.Core.Domain;
using DevCraft.Core.Workflow;

using Harness = DevCraft.Core.Tests.EngineHarness;

namespace DevCraft.Core.Tests;

/// <summary>
/// Loop control (WI-133 R5.1 to R5.6, R4.3): automatic resolution attempts are counted per Feature and original stage,
/// stop at the limit with one escalation entry, and are never requeued beyond it, not even after a restart.
/// </summary>
public class ResolutionLoopTests
{
    private static readonly TimeSpan Step = TimeSpan.FromMinutes(1);

    /// <summary>A Full-level Research Feature with a Research agent and a Blocked agent, and the given limit.</summary>
    private static Feature Loop(Harness h, int limit = 2)
    {
        h.Options.MaxBlockResolutionAttempts = limit;
        h.AddAgent(FeatureStatus.Blocked);
        h.AddAgent(FeatureStatus.Research);
        return h.AddFeature(FeatureStatus.Research, AutomationLevel.Full);
    }

    private static async Task TickAsync(Harness h, bool startup = false)
    {
        h.Clock.Advance(Step);
        await h.Engine().TickAsync(startup);
    }

    private static AgentRun Open(Harness h, AgentRunKind kind) =>
        h.Context.AgentRuns.Single(r => r.EndedAt == null && r.Kind == kind);

    private static Feature Reload(Harness h, Guid id)
    {
        var feature = h.Context.Features.Single(f => f.Id == id);
        h.Context.Entry(feature).Reload();
        return feature;
    }

    private static List<FeatureLog> Escalations(Harness h, Guid featureId) =>
        h.Context.FeatureLogs.Where(l => l.FeatureId == featureId).AsEnumerable()
            .Where(l => l.Content?.StartsWith("Automatic resolution stopped", StringComparison.Ordinal) == true).ToList();

    private static int Resolvers(Harness h) => h.Context.AgentRuns.Count(r => r.Kind == AgentRunKind.Blocked);

    /// <summary>The open resolver answers and unblocks; its session ends; the next tick resumes the step.</summary>
    private static async Task ResolveAsync(Harness h)
    {
        Assert.True(new AgentRunReporter(h.Context, h.Clock).Unblock(Open(h, AgentRunKind.Blocked).Id, "answered from the code").Ok);
        h.Launcher.ExitAll();
        await TickAsync(h);
    }

    /// <summary>The open step run blocks with a question; its session ends; the next tick may start a resolver.</summary>
    private static async Task BlockStepAsync(Harness h, string question)
    {
        Assert.True(new AgentRunReporter(h.Context, h.Clock).Block(Open(h, AgentRunKind.StepAgent).Id, question).Ok);
        h.Launcher.ExitAll();
        await TickAsync(h);
    }

    [Fact]
    public async Task Tick_BlockResolveBlock_StopsAtLimit2_ThirdBlockEscalatesOnce()
    {
        using var h = new Harness();
        var feature = Loop(h);
        await TickAsync(h);
        await BlockStepAsync(h, "Question key: q1\nWhich format?");
        await ResolveAsync(h);
        await BlockStepAsync(h, "Question key: q2\nWhich format, again?");
        await ResolveAsync(h);

        await BlockStepAsync(h, "Question key: q3\nStill which format?");
        await TickAsync(h);
        await TickAsync(h);

        Assert.Equal(2, Resolvers(h));
        Assert.Equal(FeatureStatus.Blocked, Reload(h, feature.Id).Status);
        var escalation = Assert.Single(Escalations(h, feature.Id));
        Assert.Contains("after 2 attempts", escalation.Content);
        Assert.Contains("Unblock", escalation.Content);
        Assert.Contains("Run", escalation.Content);
        Assert.Contains(h.Context.FeatureLogs.ToList(), l => l.Content == "Blocked run started (attempt 2 of 2).");
    }

    [Fact]
    public async Task Tick_RewordedQuestion_DoesNotResetCount()
    {
        using var h = new Harness();
        var feature = Loop(h, limit: 1);
        await TickAsync(h);
        await BlockStepAsync(h, "Question key: format\nWhich date format?");
        await ResolveAsync(h);

        await BlockStepAsync(h, "Question key: something-else\nA completely different wording of the same question.");

        Assert.Equal(1, Resolvers(h));
        Assert.Single(Escalations(h, feature.Id));
        Assert.Equal(1, Reload(h, feature.Id).ResolutionAttempts);
    }

    /// <summary>R5.3: blocks DevCraft writes for timeouts count like any other.</summary>
    [Fact]
    public async Task Tick_RepeatedStepTimeouts_CountTowardLimit()
    {
        using var h = new Harness();
        var feature = Loop(h, limit: 1);
        await TickAsync(h);
        h.Clock.Advance(h.Options.AgentTimeout);
        await TickAsync(h);
        await TickAsync(h);
        await ResolveAsync(h);

        h.Clock.Advance(h.Options.AgentTimeout);
        await TickAsync(h);
        await TickAsync(h);

        Assert.Equal(2, h.Context.AgentRuns.Count(r => r.Outcome == AgentRunOutcome.TimedOut));
        Assert.Equal(1, Resolvers(h));
        Assert.Single(Escalations(h, feature.Id));
    }

    [Fact]
    public async Task Tick_AtLimit_EscalationEntryWrittenOncePerBlock()
    {
        using var h = new Harness();
        var feature = Loop(h, limit: 1);
        await TickAsync(h);
        await BlockStepAsync(h, "q1");
        await ResolveAsync(h);
        await BlockStepAsync(h, "q2");

        for (var i = 0; i < 5; i++)
        {
            await TickAsync(h);
        }

        Assert.Single(Escalations(h, feature.Id));
        Assert.NotNull(Reload(h, feature.Id).ResolutionEscalatedAt);
    }

    [Fact]
    public async Task LimitZero_NoResolverStarts_EscalatesOnce()
    {
        using var h = new Harness();
        var feature = Loop(h, limit: 0);
        new FeatureWorkflow(h.Context, h.Clock).Block(feature.Id, LogAuthor.Operator, "stuck");

        await TickAsync(h);
        await TickAsync(h);

        Assert.Equal(0, Resolvers(h));
        Assert.Contains("after 0 attempts", Assert.Single(Escalations(h, feature.Id)).Content);
    }

    /// <summary>PD6, R5.5: a limit of 0 stops automatic starts only; the operator's Run still starts one resolver.</summary>
    [Fact]
    public async Task LimitZero_OperatorRun_StartsOneResolver()
    {
        using var h = new Harness();
        var feature = Loop(h, limit: 0);
        new FeatureWorkflow(h.Context, h.Clock).Block(feature.Id, LogAuthor.Operator, "stuck");
        await TickAsync(h);
        Assert.Equal(0, Resolvers(h));

        Reload(h, feature.Id).RunRequested = true;
        h.Context.SaveChanges();
        await TickAsync(h);

        Assert.Equal(1, Resolvers(h));
        Assert.False(Reload(h, feature.Id).RunRequested);
        Assert.Contains(h.Context.FeatureLogs.ToList(), l => l.Content == "Blocked run started after the operator's Run (attempt 1; the automatic limit is 0).");
    }

    /// <summary>R5.6, PD3: a resolver released by a restart may start again, but its attempt counts.</summary>
    [Fact]
    public async Task Restart_ReleasedResolver_RestartsWithinLimit_NeverBeyond()
    {
        using var h = new Harness();
        var feature = Loop(h);
        new FeatureWorkflow(h.Context, h.Clock).Block(feature.Id, LogAuthor.Operator, "stuck");
        await TickAsync(h);

        await TickAsync(h, startup: true);
        await TickAsync(h);
        Assert.Equal(2, Resolvers(h));
        await TickAsync(h, startup: true);
        await TickAsync(h);
        await TickAsync(h);

        Assert.Equal(2, Resolvers(h));
        Assert.All(h.Context.AgentRuns.ToList(), r => Assert.Equal(AgentRunOutcome.Released, r.Outcome));
        Assert.Equal(2, Reload(h, feature.Id).ResolutionAttempts);
        Assert.Single(Escalations(h, feature.Id));
    }

    [Fact]
    public async Task Restart_AtLimit_NothingRequeued()
    {
        using var h = new Harness();
        var feature = Loop(h, limit: 1);
        new FeatureWorkflow(h.Context, h.Clock).Block(feature.Id, LogAuthor.Operator, "stuck");
        await TickAsync(h);

        await TickAsync(h, startup: true);
        await TickAsync(h);
        await TickAsync(h, startup: true);
        await TickAsync(h);

        Assert.Equal(1, Resolvers(h));
        Assert.Single(h.Launcher.Launches);
    }

    /// <summary>R4.3: a resolver that cannot start counts its attempt and leaves an actionable comment.</summary>
    [Fact]
    public async Task ResolverLaunchFailure_CountsAttempt_ActionableComment()
    {
        using var h = new Harness();
        var feature = Loop(h);
        new FeatureWorkflow(h.Context, h.Clock).Block(feature.Id, LogAuthor.Operator, "stuck");
        h.Launcher.Fail = _ => new InvalidOperationException("The interactive terminal could not be opened.");

        await TickAsync(h);
        await TickAsync(h);

        Assert.Equal(1, Resolvers(h));
        Assert.Equal(1, Reload(h, feature.Id).ResolutionAttempts);
        Assert.Contains(h.Context.FeatureLogs.ToList(), l => l.Content!.Contains(RunMessages.ResolverAction, StringComparison.Ordinal));
        Assert.Equal(FeatureStatus.Blocked, Reload(h, feature.Id).Status);
    }

    [Fact]
    public async Task OperatorCancelResolver_NoAutomaticRestart_ChangesKept()
    {
        using var h = new Harness();
        var feature = Loop(h);
        new FeatureWorkflow(h.Context, h.Clock).Block(feature.Id, LogAuthor.Operator, "stuck");
        await TickAsync(h);
        var copy = Open(h, AgentRunKind.Blocked).WorkingDirectory!;
        h.Git.Dirty.Add(copy);

        h.Engine().StopRuns(feature.Id, null);
        await TickAsync(h);
        await TickAsync(h);

        Assert.Equal(AgentRunOutcome.Canceled, h.Context.AgentRuns.Single().Outcome);
        Assert.Single(h.Launcher.Launches);
        Assert.Empty(h.Git.Resets);
        Assert.Contains(copy, h.Git.Dirty);
    }

    /// <summary>Acceptance criterion (API failure): the block report fails, the agent exits, DevCraft blocks and that counts.</summary>
    [Fact]
    public async Task BlockReportFails_AgentExitsWithoutReport_NoteFailureBlocks_CountsAttempt()
    {
        using var h = new Harness();
        var feature = Loop(h, limit: 1);
        await TickAsync(h);
        h.Launcher.ExitAll();
        await TickAsync(h);
        Assert.Equal(1, Resolvers(h));
        await ResolveAsync(h);

        h.Launcher.ExitAll();
        await TickAsync(h);
        await TickAsync(h);

        Assert.Equal(2, h.Context.FeatureLogs.Count(l => l.FeatureId == feature.Id && l.Type == LogType.Block));
        Assert.Equal(1, Resolvers(h));
        Assert.Single(Escalations(h, feature.Id));
    }

    /// <summary>R5.5: Run on a blocked Feature whose block already had a resolver starts one; the request is consumed.</summary>
    [Fact]
    public async Task Tick_BlockedAlreadyTried_RunRequested_StartsResolver_FlagConsumed()
    {
        using var h = new Harness();
        var feature = Loop(h);
        new FeatureWorkflow(h.Context, h.Clock).Block(feature.Id, LogAuthor.Operator, "stuck");
        await TickAsync(h);
        Assert.True(new AgentRunReporter(h.Context, h.Clock).Comment(Open(h, AgentRunKind.Blocked).Id, "Operator: choose A or B.").Ok);
        h.Launcher.ExitAll();
        await TickAsync(h);
        Assert.Equal(1, Resolvers(h));

        Reload(h, feature.Id).RunRequested = true;
        h.Context.SaveChanges();
        await TickAsync(h);

        Assert.Equal(2, Resolvers(h));
        Assert.False(Reload(h, feature.Id).RunRequested);
    }

    /// <summary>A3 (guard): at level None a resolver starts after Run, and the request is consumed.</summary>
    [Fact]
    public async Task Tick_NoneBlocked_RunRequested_ResolverStarts_FlagConsumed()
    {
        using var h = new Harness();
        h.AddAgent(FeatureStatus.Blocked);
        var feature = h.AddFeature(FeatureStatus.Research, AutomationLevel.None);
        new FeatureWorkflow(h.Context, h.Clock).Block(feature.Id, LogAuthor.Operator, "stuck");
        Reload(h, feature.Id).RunRequested = true;
        h.Context.SaveChanges();

        await TickAsync(h);

        Assert.Equal(1, Resolvers(h));
        Assert.False(Reload(h, feature.Id).RunRequested);
    }

    /// <summary>
    /// R5.7 (guard): start rules are unchanged, so a request already set when the copy became quarantined still starts the
    /// resolver and is consumed. The operator's Run on a quarantined blocked Feature is refused up front (BlockedState).
    /// </summary>
    [Fact]
    public async Task Tick_BlockedQuarantinedCopy_RunRequested_StartsResolver_FlagConsumed()
    {
        using var h = new Harness();
        var feature = Loop(h);
        new FeatureWorkflow(h.Context, h.Clock).Block(feature.Id, LogAuthor.Operator, "stuck");
        var loaded = Reload(h, feature.Id);
        h.Context.Repos.Single(r => r.Id == loaded.RepoId).CleanupStatus = RepoCleanupStatus.Failed;
        loaded.RunRequested = true;
        h.Context.SaveChanges();

        await TickAsync(h);

        Assert.Equal(1, Resolvers(h));
        Assert.False(Reload(h, feature.Id).RunRequested);
    }

    /// <summary>R5.5, PD9: a request that was never consumed does not carry over to the step after Unblock.</summary>
    [Fact]
    public async Task Unblock_AfterRefusedOrTriedRun_StepDoesNotStartAsIfRunPressed()
    {
        using var h = new Harness(maxAgents: 1);
        h.AddAgent(FeatureStatus.Research, gated: true);
        var feature = h.AddFeature(FeatureStatus.Research, AutomationLevel.Gated);
        new FeatureWorkflow(h.Context, h.Clock).Block(feature.Id, LogAuthor.Operator, "stuck");
        Reload(h, feature.Id).RunRequested = true;
        h.Context.SaveChanges();
        await TickAsync(h);

        new FeatureWorkflow(h.Context, h.Clock).Unblock(feature.Id, "answered", LogAuthor.Operator);
        await TickAsync(h);

        Assert.False(Reload(h, feature.Id).RunRequested);
        Assert.Empty(h.Launcher.Launches);
        Assert.Equal(FeatureStatus.Research, Reload(h, feature.Id).Status);
    }

    /// <summary>WI-133 TASK-029: the step started after an unblock resumes from that block; the next one does not.</summary>
    [Fact]
    public async Task StepAfterUnblock_PromptHasResumeSection_OnlyOnce()
    {
        using var h = new Harness();
        var feature = Loop(h);
        await TickAsync(h);
        Assert.DoesNotContain(AgentPromptBuilder.ResumeHeading, File.ReadAllText(h.Launcher.Launches[0].PromptFile));
        await BlockStepAsync(h, "Which format?");
        var block = h.Context.FeatureLogs.Single(l => l.Type == LogType.Block);
        await ResolveAsync(h);

        var resumed = File.ReadAllText(h.Launcher.Launches[2].PromptFile);
        Assert.Contains(AgentPromptBuilder.ResumeHeading, resumed);
        Assert.Contains(block.Id.ToString(), resumed);

        h.Engine().StopRuns(feature.Id, null);
        Reload(h, feature.Id).RunRequested = true;
        h.Context.SaveChanges();
        await TickAsync(h);
        Assert.DoesNotContain(AgentPromptBuilder.ResumeHeading, File.ReadAllText(h.Launcher.Launches[3].PromptFile));
    }

    /// <summary>PR #11 review nit 1: a resumed step a restart released, before it read the block, resumes again on its rerun.</summary>
    [Fact]
    public async Task ResumedStepReleasedByRestart_RerunStillHasResumeSection()
    {
        using var h = new Harness();
        Loop(h);
        await TickAsync(h);
        await BlockStepAsync(h, "Which format?");
        await ResolveAsync(h);
        Assert.Contains(AgentPromptBuilder.ResumeHeading, File.ReadAllText(h.Launcher.Launches[2].PromptFile));

        await TickAsync(h, startup: true);
        await TickAsync(h);

        Assert.Equal(AgentRunOutcome.Released, h.Context.AgentRuns.Single(r => r.Id == h.Launcher.Launches[2].RunId).Outcome);
        Assert.Contains(AgentPromptBuilder.ResumeHeading, File.ReadAllText(h.Launcher.Launches[3].PromptFile));
    }
}
