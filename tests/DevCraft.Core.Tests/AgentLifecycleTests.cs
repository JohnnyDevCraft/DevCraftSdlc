using DevCraft.Core.Automation;
using DevCraft.Core.Domain;
using DevCraft.Core.Workflow;
using Microsoft.Extensions.Logging;

namespace DevCraft.Core.Tests;

/// <summary>
/// The run lifecycle (Spec R4, R6.2, R6.3, R6.7, R8, R10): an accepted report is the only completion; completion,
/// cancel, timeout and unexpected exit all end through one stop sequence; the next stage never starts beside a dying
/// agent.
/// </summary>
public class AgentLifecycleTests
{
    private const string Secret = "secret-token-value-123";

    private static EngineHarness Harness(int maxAgents = 2)
    {
        var h = new EngineHarness(maxAgents);
        h.Options.ApiToken = Secret;
        return h;
    }

    /// <summary>A Full-level Discovery Feature with agents for Discovery and the next stage, its first run started.</summary>
    private static async Task<(Feature Feature, AgentRun Run, SessionIdentity Identity)> RunningAsync(EngineHarness h, AutomationLevel level = AutomationLevel.Full)
    {
        h.AddAgent(FeatureStatus.Discovery);
        h.AddAgent(FeatureStatus.Clarification);
        var feature = h.AddFeature(FeatureStatus.Discovery, level);
        if (level != AutomationLevel.Full)
        {
            h.Context.Features.Single(f => f.Id == feature.Id).RunRequested = true;
            h.Context.SaveChanges();
        }

        await h.Engine().TickAsync();
        var run = h.Context.AgentRuns.Single();
        return (feature, run, h.Launcher.Identities.Single(i => i.RunId == run.Id));
    }

    private static AgentRun Reload(EngineHarness h, Guid runId)
    {
        var run = h.Context.AgentRuns.Single(r => r.Id == runId);
        h.Context.Entry(run).Reload();
        return run;
    }

    private static int EngineEntries(EngineHarness h, Guid featureId) =>
        h.Context.FeatureLogs.Count(l => l.FeatureId == featureId && (l.Type == LogType.Comment || l.Type == LogType.Block));

    /// <summary>
    /// WI-133 R2.4, TASK-013 (guard): the slot is released only after the old session is gone, and nothing resets, cleans
    /// or discards the copy's uncommitted changes on the way.
    /// </summary>
    [Fact]
    public async Task ReportedRun_DirtyCopy_SlotReleasedAfterSessionGone_ChangesKept()
    {
        using var h = Harness();
        var (feature, run, identity) = await RunningAsync(h);
        var copy = run.WorkingDirectory!;
        h.Git.Dirty.Add(copy);
        h.Launcher.IgnoreStop.Add(identity.LeaderPid);
        Assert.True(new AgentRunReporter(h.Context, h.Clock).Block(run.Id, "Question key: copy\nneed a decision").Ok);

        h.Clock.Advance(h.Options.ReportSettle);
        await h.Engine().TickAsync();
        Assert.Single(h.Launcher.CallsOf("RequestStop"));
        Assert.True(h.Context.Features.Single(f => f.Id == feature.Id).IsActive);

        h.Launcher.Alive.Remove(identity.LeaderPid);
        await h.Engine().TickAsync();

        Assert.False(h.Context.Features.Single(f => f.Id == feature.Id).IsActive);
        Assert.NotNull(Reload(h, run.Id).EndedAt);
        Assert.Empty(h.Git.Resets);
        Assert.Contains(copy, h.Git.Dirty);
    }

    [Fact]
    public async Task Report_StopsGracefully_ClosesWindow_ThenStartsNextStage()
    {
        using var h = Harness();
        var (feature, run, identity) = await RunningAsync(h);
        h.Launcher.IgnoreStop.Add(identity.LeaderPid);
        Assert.True(new AgentRunReporter(h.Context, h.Clock).Complete(run.Id, "done").Ok);

        await h.Engine().TickAsync();
        Assert.Empty(h.Launcher.CallsOf("RequestStop"));

        h.Clock.Advance(h.Options.ReportSettle + TimeSpan.FromSeconds(1));
        await h.Engine().TickAsync();

        Assert.Equal([identity], h.Launcher.CallsOf("RequestStop"));
        Assert.Null(Reload(h, run.Id).EndedAt);
        Assert.True(h.Context.Features.Single(f => f.Id == feature.Id).IsActive);
        Assert.Single(h.Launcher.Launches);

        h.Launcher.Alive.Remove(identity.LeaderPid);
        await h.Engine().TickAsync();

        var closed = Reload(h, run.Id);
        Assert.Equal(AgentRunOutcome.Completed, closed.Outcome);
        Assert.Equal(AgentRunEndReason.Report, closed.EndReason);
        Assert.Equal([identity], h.Launcher.CallsOf("CloseWindow"));
        Assert.Empty(h.Launcher.CallsOf("ForceStop"));
        Assert.Equal(2, h.Launcher.Launches.Count);
        var next = h.Launcher.Identities[1];
        Assert.NotEqual(identity, next);
        Assert.Equal(FeatureStatus.Clarification, h.Context.AgentRuns.Single(r => r.Id == next.RunId).Status);
    }

    [Fact]
    public async Task Report_AgentIgnoresStop_IsForcedAfterGrace()
    {
        using var h = Harness();
        var (_, run, identity) = await RunningAsync(h);
        h.Launcher.IgnoreStop.Add(identity.LeaderPid);
        new AgentRunReporter(h.Context, h.Clock).Complete(run.Id, "done");
        h.Clock.Advance(h.Options.ReportSettle + TimeSpan.FromSeconds(1));
        await h.Engine().TickAsync();

        h.Clock.Advance(h.Options.StopGrace - TimeSpan.FromSeconds(2));
        await h.Engine().TickAsync();
        Assert.Empty(h.Launcher.CallsOf("ForceStop"));

        h.Clock.Advance(TimeSpan.FromSeconds(3));
        await h.Engine().TickAsync();
        Assert.Equal([identity], h.Launcher.CallsOf("ForceStop"));
        Assert.NotNull(Reload(h, run.Id).StopForcedAt);

        await h.Engine().TickAsync();
        var closed = Reload(h, run.Id);
        Assert.Equal(AgentRunOutcome.Completed, closed.Outcome);
        Assert.Single(h.Launcher.CallsOf("ForceStop"));
        Assert.Single(h.Launcher.CallsOf("CloseWindow"));
        Assert.Contains(h.Log.Entries, e => e.Message.Contains("forced", StringComparison.OrdinalIgnoreCase) && e.Message.Contains(run.Id.ToString()));
    }

    [Fact]
    public async Task NextStage_NeverStarts_WhileOldSessionAlive()
    {
        using var h = Harness();
        var (feature, run, identity) = await RunningAsync(h);
        h.Launcher.IgnoreStop.Add(identity.LeaderPid);
        new AgentRunReporter(h.Context, h.Clock).Complete(run.Id, "done");

        for (var i = 0; i < 6; i++)
        {
            h.Clock.Advance(TimeSpan.FromSeconds(1));
            await h.Engine().TickAsync();
        }

        Assert.Single(h.Launcher.Launches);
        Assert.Null(Reload(h, run.Id).EndedAt);
        Assert.True(h.Context.Features.Single(f => f.Id == feature.Id).IsActive);
        Assert.NotNull(h.Context.Features.Single(f => f.Id == feature.Id).RepoId);
    }

    public enum Ending
    {
        ExitZero,
        ExitOne,
        WindowClosed,
    }

    [Theory]
    [InlineData(Ending.ExitZero)]
    [InlineData(Ending.ExitOne)]
    [InlineData(Ending.WindowClosed)]
    public async Task ExitWithoutReport_Fails_NeverCompletes(Ending ending)
    {
        using var h = Harness();
        var (feature, run, identity) = await RunningAsync(h);
        h.Launcher.Stragglers[identity.LeaderPid] = [9001];
        if (ending == Ending.WindowClosed)
        {
            h.Launcher.Alive.Remove(identity.LeaderPid);
        }
        else
        {
            // The agent exited (either code); the script waits at its review prompt.
            h.Launcher.Exited.Add(identity.LeaderPid);
        }

        await h.Engine().TickAsync();

        var closed = Reload(h, run.Id);
        Assert.Equal(AgentRunOutcome.Failed, closed.Outcome);
        Assert.Equal(ending == Ending.WindowClosed ? AgentRunEndReason.WindowClosed : AgentRunEndReason.Exit, closed.EndReason);
        var loaded = h.Context.Features.Single(f => f.Id == feature.Id);
        Assert.Equal(FeatureStatus.Blocked, loaded.Status);
        Assert.Equal([identity], h.Launcher.CallsOf("StopMembers"));
        Assert.Empty(h.Launcher.CallsOf("StopLeader"));
        Assert.Empty(h.Launcher.CallsOf("CloseWindow"));
        Assert.Empty(h.Launcher.CallsOf("RequestStop"));
        Assert.Empty(h.Launcher.CallsOf("ForceStop"));
        Assert.Equal(1, EngineEntries(h, feature.Id));
        Assert.DoesNotContain(h.Context.FeatureLogs.ToList(), l => l.FeatureId == feature.Id && l.Type == LogType.Complete);
    }

    [Fact]
    public async Task ExitWithoutReport_WorkInit_SetsTheItemError()
    {
        using var h = Harness();
        h.Options.BuiltInAgents = new BuiltInAgentChoice("Claude Code", "opus", null);
        h.System.Active = true;
        var item = new WorkItemWorkflow(h.Context, h.Clock).Create(new WorkItem { Name = "New", AutomationLevel = AutomationLevel.Full });
        var project = new Project { Name = "Api", RemoteRepoUrl = "https://example.test/api" };
        h.Context.Projects.Add(project);
        h.Context.SaveChanges();
        new WorkItemProjectWorkflow(h.Context, h.Clock).Add(item.Id, project.Id, writes: true);
        Assert.True(new WorkItemWorkflow(h.Context, h.Clock).MarkReady(item.Id).Ok);
        await h.Engine().TickAsync();

        h.Launcher.ExitAll();
        await h.Engine().TickAsync();

        var run = h.Context.AgentRuns.Single();
        Assert.Equal(AgentRunOutcome.Failed, run.Outcome);
        Assert.Contains(RunMessages.WindowClosed, h.Context.WorkItems.Single(w => w.Id == item.Id).LastError);
    }

    [Fact]
    public async Task Cancel_StopsSessionAndWindow_ClosesCanceled()
    {
        using var h = Harness();
        var (feature, run, identity) = await RunningAsync(h);
        h.Launcher.IgnoreStop.Add(identity.LeaderPid);

        h.Engine().StopRuns(feature.Id, null);

        Assert.Equal(["RequestStop", "ForceStop", "CloseWindow"],
            h.Launcher.Calls.Where(c => c.Identity == identity && c.Call != "Release").Select(c => c.Call));
        var closed = Reload(h, run.Id);
        Assert.Equal(AgentRunOutcome.Canceled, closed.Outcome);
        Assert.Equal(AgentRunEndReason.Cancel, closed.EndReason);
        Assert.False(h.Context.Features.Single(f => f.Id == feature.Id).IsActive);
        Assert.Contains(h.Context.FeatureLogs.ToList(), l => l.FeatureId == feature.Id && l.Content == RunMessages.Canceled);
    }

    [Fact]
    public async Task Cancel_GracefulStop_NeedsNoForce()
    {
        using var h = Harness();
        var (feature, _, identity) = await RunningAsync(h);

        h.Engine().StopRuns(feature.Id, null);

        Assert.Empty(h.Launcher.CallsOf("ForceStop"));
        Assert.Equal([identity], h.Launcher.CallsOf("CloseWindow"));
    }

    [Fact]
    public async Task Timeout_UnattendedRun_StoppedAndTimedOut()
    {
        using var h = Harness();
        var (feature, run, identity) = await RunningAsync(h);

        h.Clock.Advance(h.Options.AgentTimeout + TimeSpan.FromMinutes(1));
        await h.Engine().TickAsync();
        Assert.Equal([identity], h.Launcher.CallsOf("RequestStop"));
        await h.Engine().TickAsync();

        var closed = Reload(h, run.Id);
        Assert.Equal(AgentRunOutcome.TimedOut, closed.Outcome);
        Assert.Equal(AgentRunEndReason.Timeout, closed.EndReason);
        Assert.Equal([identity], h.Launcher.CallsOf("CloseWindow"));
        var block = Assert.Single(h.Context.FeatureLogs.Where(l => l.FeatureId == feature.Id && l.Type == LogType.Block).ToList());
        Assert.Contains(RunMessages.TimedOut(h.Options.AgentTimeout), block.Content);
    }

    /// <summary>WI-133 R6.1 (reversed from beta.13): an attended managed Feature run times out at the agent timeout.</summary>
    [Fact]
    public async Task Timeout_AttendedFeatureRun_TimesOutAtAgentTimeout()
    {
        using var h = Harness();
        var (feature, run, _) = await RunningAsync(h, AutomationLevel.None);

        h.Clock.Advance(h.Options.AgentTimeout + TimeSpan.FromMinutes(1));
        await h.Engine().TickAsync();
        await h.Engine().TickAsync();

        var closed = Reload(h, run.Id);
        Assert.True(closed.Attended);
        Assert.Equal((AgentRunOutcome.TimedOut, AgentRunEndReason.Timeout), (closed.Outcome, closed.EndReason));
        Assert.Single(h.Launcher.CallsOf("RequestStop"));
        Assert.Equal(FeatureStatus.Blocked, h.Context.Features.Single(f => f.Id == feature.Id).Status);
    }

    /// <summary>WI-133 R1.5, R6.1: attended WorkItem Init (a tracker sign-in) is not bounded by the agent timeout.</summary>
    [Fact]
    public async Task Timeout_AttendedWorkItemInit_NeverTimedOut()
    {
        using var h = Harness();
        h.Options.BuiltInAgents = new BuiltInAgentChoice("Claude Code", "opus", null);
        var item = new WorkItemWorkflow(h.Context, h.Clock).Create(new WorkItem { Name = "Sign in", System = WorkItemSystem.ADO });
        var project = new Project { Name = "Api", RemoteRepoUrl = "https://example.test/api" };
        h.Context.Projects.Add(project);
        h.Context.SaveChanges();
        new WorkItemProjectWorkflow(h.Context, h.Clock).Add(item.Id, project.Id, writes: true);
        Assert.True(h.Engine().StartWorkInitInteractive(item.Id).Ok);

        h.Clock.Advance(h.Options.AgentTimeout * 10);
        await h.Engine().TickAsync();

        var run = h.Context.AgentRuns.Single();
        Assert.True(run.Attended);
        Assert.Null(run.EndedAt);
        Assert.Empty(h.Launcher.CallsOf("RequestStop"));
    }

    /// <summary>WI-133 R6.4: a timeout with no wait evidence is reported as a timeout only; no question is invented.</summary>
    [Fact]
    public async Task Timeout_WithoutWaitEvidence_ReportsTimeoutOnly_NoQuestionText()
    {
        using var h = Harness();
        var (feature, _, _) = await RunningAsync(h, AutomationLevel.None);

        h.Clock.Advance(h.Options.AgentTimeout + TimeSpan.FromMinutes(1));
        await h.Engine().TickAsync();
        await h.Engine().TickAsync();

        var block = h.Context.FeatureLogs.Single(l => l.FeatureId == feature.Id && l.Type == LogType.Block);
        Assert.Contains(RunMessages.TimedOut(h.Options.AgentTimeout), block.Content);
        Assert.DoesNotContain("question", block.Content, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("last message", block.Content, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>WI-133 R6.5: silence before the timeout (a long quiet build) is never treated as a prompt.</summary>
    [Fact]
    public async Task LongQuietRun_BeforeTimeout_IsNotStopped()
    {
        using var h = Harness();
        var (_, run, _) = await RunningAsync(h, AutomationLevel.None);

        h.Clock.Advance(h.Options.AgentTimeout - TimeSpan.FromMinutes(1));
        await h.Engine().TickAsync();

        Assert.Null(Reload(h, run.Id).EndedAt);
        Assert.Empty(h.Launcher.CallsOf("RequestStop"));
    }

    /// <summary>WI-133 TASK-016: a timed-out resolver or review leaves a comment only; it never blocks the Feature.</summary>
    [Fact]
    public async Task Timeout_ResolverOrReview_CommentsOnly_NeverBlocks()
    {
        using var h = Harness(maxAgents: 4);
        h.AddAgent(FeatureStatus.Blocked);
        var blocked = h.AddFeature(FeatureStatus.Research, AutomationLevel.None);
        new FeatureWorkflow(h.Context, h.Clock).Block(blocked.Id, LogAuthor.Operator, "stuck");
        h.Context.Features.Single(f => f.Id == blocked.Id).RunRequested = true;
        var approval = h.AddFeature(FeatureStatus.Approval, AutomationLevel.None);
        h.Context.Features.Single(f => f.Id == approval.Id).PullRequestUrl = "https://github.com/o/r/pull/9";
        h.Context.Features.Single(f => f.Id == approval.Id).StatusChangedAt = h.Clock.UtcNow;
        h.Context.ReviewAgents.Add(new ReviewAgent { Name = "Security", System = h.System, Model = h.Model, Active = true });
        h.Context.SaveChanges();
        await h.PollAsync(approval);
        await h.Engine().TickAsync();
        Assert.Equal(2, h.Context.AgentRuns.Count());

        h.Clock.Advance(h.Options.AgentTimeout + TimeSpan.FromMinutes(1));
        await h.Engine().TickAsync();
        await h.Engine().TickAsync();

        Assert.All(h.Context.AgentRuns.ToList(), r => Assert.Equal(AgentRunOutcome.TimedOut, r.Outcome));
        Assert.Equal(FeatureStatus.Blocked, h.Context.Features.Single(f => f.Id == blocked.Id).Status);
        Assert.Equal(FeatureStatus.Approval, h.Context.Features.Single(f => f.Id == approval.Id).Status);
        Assert.Single(h.Context.FeatureLogs.Where(l => l.Type == LogType.Block).ToList());
        Assert.Contains(h.Context.FeatureLogs.ToList(), l => l.FeatureId == approval.Id && l.Type == LogType.Comment
                                                             && l.Content!.Contains(RunMessages.TimedOut(h.Options.AgentTimeout)));
    }

    [Fact]
    public async Task LateOrDuplicateReport_NoDoubleTransition()
    {
        using var h = Harness();
        var (feature, run, identity) = await RunningAsync(h);
        h.Launcher.IgnoreStop.Add(identity.LeaderPid);
        var reporter = new AgentRunReporter(h.Context, h.Clock);
        Assert.True(reporter.Complete(run.Id, "done").Ok);
        h.Clock.Advance(h.Options.ReportSettle + TimeSpan.FromSeconds(1));
        await h.Engine().TickAsync();

        // A second report while the session is stopping is refused.
        Assert.False(reporter.Complete(run.Id, "again").Ok);

        h.Launcher.Alive.Remove(identity.LeaderPid);
        await h.Engine().TickAsync();
        Assert.Equal(1, h.Context.FeatureLogs.Count(l => l.FeatureId == feature.Id && l.Type == LogType.Complete));
        Assert.Equal(FeatureStatus.Clarification, h.Context.Features.Single(f => f.Id == feature.Id).Status);
    }

    [Fact]
    public async Task StaleStageReport_IsIgnored_AndClosedCanceled()
    {
        using var h = Harness();
        var (feature, run, _) = await RunningAsync(h);
        var loaded = h.Context.Features.Single(f => f.Id == feature.Id);
        loaded.Status = FeatureStatus.Research;
        h.Context.SaveChanges();

        Assert.False(new AgentRunReporter(h.Context, h.Clock).Complete(run.Id, "late").Ok);
        h.Launcher.ExitAll();
        await h.Engine().TickAsync();

        Assert.Equal(AgentRunOutcome.Canceled, Reload(h, run.Id).Outcome);
        Assert.Equal(FeatureStatus.Research, h.Context.Features.Single(f => f.Id == feature.Id).Status);
    }

    [Fact]
    public async Task Concurrency_IndependentSessions_LimitRespected()
    {
        using var h = Harness(maxAgents: 2);
        h.AddAgent(FeatureStatus.Discovery);
        var a = h.AddFeature(FeatureStatus.Discovery, AutomationLevel.Full);
        var b = h.AddFeature(FeatureStatus.Discovery, AutomationLevel.Full);
        var c = h.AddFeature(FeatureStatus.Discovery, AutomationLevel.Full);
        h.Context.Features.Single(f => f.Id == a.Id).Name = "Login page";
        h.Context.Features.Single(f => f.Id == b.Id).Name = "Billing export";
        h.Context.Features.Single(f => f.Id == a.Id).StatusChangedAt = h.Clock.UtcNow.AddHours(-3);
        h.Context.Features.Single(f => f.Id == b.Id).StatusChangedAt = h.Clock.UtcNow.AddHours(-2);
        h.Context.Features.Single(f => f.Id == c.Id).StatusChangedAt = h.Clock.UtcNow.AddHours(-1);
        h.Context.SaveChanges();

        await h.Engine().TickAsync();
        Assert.Equal(2, h.Launcher.Launches.Count);
        var runA = h.Context.AgentRuns.Single(r => r.FeatureId == a.Id);
        var runB = h.Context.AgentRuns.Single(r => r.FeatureId == b.Id);
        var idA = h.Launcher.Identities.Single(i => i.RunId == runA.Id);
        var idB = h.Launcher.Identities.Single(i => i.RunId == runB.Id);
        Assert.NotEqual(idA.LeaderPid, idB.LeaderPid);
        Assert.NotEqual(idA.SessionId, idB.SessionId);
        Assert.NotEqual(h.Launcher.Launches[0].WorkingDirectory, h.Launcher.Launches[1].WorkingDirectory);
        Assert.NotEqual(h.Launcher.Launches[0].Title, h.Launcher.Launches[1].Title);
        h.Launcher.IgnoreStop.Add(idA.LeaderPid);

        new AgentRunReporter(h.Context, h.Clock).Complete(runA.Id, "done");
        h.Clock.Advance(h.Options.ReportSettle + TimeSpan.FromSeconds(1));
        await h.Engine().TickAsync();
        Assert.Equal([idA], h.Launcher.CallsOf("RequestStop"));
        Assert.Equal(2, h.Launcher.Launches.Count);

        h.Launcher.Alive.Remove(idA.LeaderPid);
        await h.Engine().TickAsync();
        Assert.Equal(3, h.Launcher.Launches.Count);
        Assert.Contains(h.Context.AgentRuns.ToList(), r => r.FeatureId == c.Id);
        Assert.DoesNotContain(h.Launcher.Calls, call => call.Identity == idB && call.Call != "Release");
    }

    [Fact]
    public async Task OperatorActivity_NeverChangesRunState()
    {
        using var h = Harness();
        var (_, run, identity) = await RunningAsync(h, AutomationLevel.None);
        // Whatever the operator types ends up in the run log; the engine never reads it to decide anything.
        File.AppendAllText(Path.Combine(h.Options.RunLogFolder, $"{run.Id:N}.log"), "DONE\ncomplete\n[exit 0]\n");

        // Within the agent timeout: since WI-133 (R6.1) an attended Feature run is time-bound like any other.
        for (var i = 0; i < 10; i++)
        {
            h.Clock.Advance(TimeSpan.FromMinutes(5));
            await h.Engine().TickAsync();
        }

        var loaded = Reload(h, run.Id);
        Assert.Null(loaded.EndedAt);
        Assert.False(loaded.Reported);
        Assert.Equal([identity], h.Launcher.CallsOf("Release"));
        Assert.Single(h.Launcher.Calls);
    }

    [Fact]
    public async Task NonReportEndings_LogOneCommentAndReason()
    {
        var reasons = new List<AgentRunEndReason?>();
        foreach (var ending in new[] { "cancel", "exit", "window", "timeout" })
        {
            using var h = Harness();
            var (feature, run, identity) = await RunningAsync(h);
            switch (ending)
            {
                case "cancel":
                    h.Engine().StopRuns(feature.Id, null);
                    break;
                case "exit":
                    h.Launcher.Exited.Add(identity.LeaderPid);
                    await h.Engine().TickAsync();
                    break;
                case "window":
                    h.Launcher.Alive.Remove(identity.LeaderPid);
                    await h.Engine().TickAsync();
                    break;
                default:
                    h.Clock.Advance(h.Options.AgentTimeout + TimeSpan.FromMinutes(1));
                    await h.Engine().TickAsync();
                    await h.Engine().TickAsync();
                    break;
            }

            Assert.Equal(1, EngineEntries(h, feature.Id));
            reasons.Add(Reload(h, run.Id).EndReason);
            Assert.Contains(h.Log.Entries, e => e.Message.Contains($"script PID {identity.LeaderPid}") && e.Message.Contains("gnome-terminal"));
            Assert.Contains(h.Log.Entries, e => e.Message.Contains(run.Id.ToString()) && e.Message.Contains("ended", StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(h.Log.Entries, e => e.Message.Contains(Secret) || (e.Exception ?? "").Contains(Secret));
        }

        Assert.Equal([AgentRunEndReason.Cancel, AgentRunEndReason.Exit, AgentRunEndReason.WindowClosed, AgentRunEndReason.Timeout], reasons);
    }

    [Fact]
    public async Task StopReason_Timeout_SurvivesTheAgentDying_AndClosesTimedOutOnce()
    {
        using var h = Harness();
        var (feature, run, _) = await RunningAsync(h);
        h.Clock.Advance(h.Options.AgentTimeout + TimeSpan.FromMinutes(1));
        await h.Engine().TickAsync();

        // The agent died after the stop request; the next tick must not read that as an unexpected exit.
        await h.Engine().TickAsync();
        await h.Engine().TickAsync();

        var closed = Reload(h, run.Id);
        Assert.Equal(AgentRunOutcome.TimedOut, closed.Outcome);
        Assert.Single(h.Context.FeatureLogs.Where(l => l.FeatureId == feature.Id && l.Type == LogType.Block).ToList());
    }

    [Fact]
    public async Task StopReason_ReportedRunPastTimeout_KeepsItsReportedOutcome()
    {
        using var h = Harness();
        var (_, run, identity) = await RunningAsync(h);
        h.Launcher.IgnoreStop.Add(identity.LeaderPid);
        new AgentRunReporter(h.Context, h.Clock).Complete(run.Id, "done");

        h.Clock.Advance(h.Options.AgentTimeout + TimeSpan.FromMinutes(1));
        await h.Engine().TickAsync();
        h.Launcher.Alive.Remove(identity.LeaderPid);
        await h.Engine().TickAsync();

        var closed = Reload(h, run.Id);
        Assert.Equal(AgentRunOutcome.Completed, closed.Outcome);
        Assert.Equal(AgentRunEndReason.Report, closed.EndReason);
    }

    [Fact]
    public async Task StopReason_ReportedAgentExitedBeforeSettle_ClosesWithoutStopRequest()
    {
        using var h = Harness();
        var (_, run, identity) = await RunningAsync(h);
        new AgentRunReporter(h.Context, h.Clock).Complete(run.Id, "done");
        h.Launcher.Exited.Add(identity.LeaderPid);

        await h.Engine().TickAsync();

        var closed = Reload(h, run.Id);
        Assert.Equal(AgentRunOutcome.Completed, closed.Outcome);
        Assert.Empty(h.Launcher.CallsOf("RequestStop"));
        Assert.Equal([identity], h.Launcher.CallsOf("CloseWindow"));
    }

    [Fact]
    public async Task ReportDuringExitTick_NoDoubleTransition()
    {
        using var h = Harness();
        var (feature, run, identity) = await RunningAsync(h);
        h.Launcher.Alive.Remove(identity.LeaderPid);
        var reported = false;
        h.Launcher.OnIsAlive = _ =>
        {
            if (reported)
            {
                return;
            }

            reported = true;
            // The agent's report lands through the API (its own DbContext) between the engine's query and its decision.
            using var api = h.Directory.CreateContext();
            Assert.True(new AgentRunReporter(api, h.Clock).Complete(run.Id, "done").Ok);
        };

        await h.Engine().TickAsync();

        var closed = Reload(h, run.Id);
        Assert.Equal(AgentRunOutcome.Completed, closed.Outcome);
        var loaded = h.Context.Features.Single(f => f.Id == feature.Id);
        h.Context.Entry(loaded).Reload();
        Assert.Equal(FeatureStatus.Clarification, loaded.Status);
        Assert.DoesNotContain(h.Context.FeatureLogs.ToList(), l => l.FeatureId == feature.Id && l.Type == LogType.Block);
        Assert.Equal(1, h.Context.FeatureLogs.Count(l => l.FeatureId == feature.Id && l.Type == LogType.Complete));
    }

    [Fact]
    public async Task Tick_AsksToWakeWhenTheNextStopStepIsDue()
    {
        using var h = Harness();
        var (_, run, identity) = await RunningAsync(h);
        h.Launcher.IgnoreStop.Add(identity.LeaderPid);
        Assert.Null((await h.Engine().TickAsync()).WakeAfter);

        Assert.True(new AgentRunReporter(h.Context, h.Clock).Complete(run.Id, "done").Ok);
        Assert.Equal(h.Options.ReportSettle + TimeSpan.FromSeconds(1), (await h.Engine().TickAsync()).WakeAfter);

        h.Clock.Advance(h.Options.ReportSettle);
        var requested = await h.Engine().TickAsync();
        Assert.NotNull(Reload(h, run.Id).StopRequestedAt);
        Assert.Equal(h.Options.StopGrace + TimeSpan.FromSeconds(1), requested.WakeAfter);
    }
}
