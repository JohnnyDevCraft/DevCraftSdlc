using DevCraft.Core.Automation;
using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using DevCraft.Core.Workflow;

using Harness = DevCraft.Core.Tests.EngineHarness;

namespace DevCraft.Core.Tests;

public class AutomationEngineTests
{
    [Fact]
    public async Task Tick_FullAutomation_StartsStepAgentAndLogsStart()
    {
        using var h = new Harness();
        var agent = h.AddAgent(FeatureStatus.Discovery);
        var feature = h.AddFeature(FeatureStatus.Discovery, AutomationLevel.Full);

        await h.Engine().TickAsync();

        var launch = Assert.Single(h.Launcher.Launches);
        Assert.Equal("opus", launch.Model);
        Assert.True(File.Exists(launch.PromptFile));
        Assert.Contains(feature.Id.ToString(), File.ReadAllText(launch.PromptFile));
        var loaded = h.Context.Features.Single();
        Assert.True(loaded.IsActive);
        var log = h.Context.FeatureLogs.Single();
        Assert.Equal(LogType.Start, log.Type);
        Assert.Equal(agent.Id, log.AgentId);
        Assert.NotNull(log.AgentProcessId);
        Assert.Single(h.Context.AgentRuns.Where(r => r.EndedAt == null));
    }

    [Fact]
    public async Task Tick_GatedAgent_DoesNotStartUntilRunRequested()
    {
        using var h = new Harness();
        h.AddAgent(FeatureStatus.Research, gated: true);
        var feature = h.AddFeature(FeatureStatus.Research, AutomationLevel.Gated);

        await h.Engine().TickAsync();
        Assert.Empty(h.Launcher.Launches);

        h.Context.Features.Single().RunRequested = true;
        h.Context.SaveChanges();
        await h.Engine().TickAsync();

        Assert.Single(h.Launcher.Launches);
        Assert.False(h.Context.Features.Single(f => f.Id == feature.Id).RunRequested);
    }

    [Fact]
    public async Task Tick_GatedAutomation_UngatedAgentRuns()
    {
        using var h = new Harness();
        h.AddAgent(FeatureStatus.Research, gated: false);
        h.AddFeature(FeatureStatus.Research, AutomationLevel.Gated);

        await h.Engine().TickAsync();

        Assert.Single(h.Launcher.Launches);
    }

    [Fact]
    public async Task Tick_NoneAutomation_StartsOnlyOnRunRequest()
    {
        using var h = new Harness();
        h.AddAgent(FeatureStatus.Planning);
        h.AddFeature(FeatureStatus.Planning, AutomationLevel.None);

        await h.Engine().TickAsync();
        Assert.Empty(h.Launcher.Launches);

        h.Context.Features.Single().RunRequested = true;
        h.Context.SaveChanges();
        await h.Engine().TickAsync();
        Assert.Single(h.Launcher.Launches);
    }

    [Fact]
    public async Task Tick_NoneAutomationRunRequest_OpensInteractiveRun()
    {
        using var h = new Harness();
        h.AddAgent(FeatureStatus.Planning);
        h.AddFeature(FeatureStatus.Planning, AutomationLevel.None);
        h.Context.Features.Single().RunRequested = true;
        h.Context.SaveChanges();

        await h.Engine().TickAsync();

        Assert.Single(h.Launcher.Launches);
        Assert.True(h.Context.AgentRuns.Single().Interactive);
        Assert.True(h.Context.AgentRuns.Single().Attended);
    }

    [Fact]
    public async Task Tick_FullRunRequested_OpensTerminal_Unattended()
    {
        using var h = new Harness();
        h.AddAgent(FeatureStatus.Research);
        h.AddFeature(FeatureStatus.Research, AutomationLevel.Full);
        h.Context.Features.Single().RunRequested = true;
        h.Context.SaveChanges();

        await h.Engine().TickAsync();

        Assert.Single(h.Launcher.Launches);
        Assert.True(h.Context.AgentRuns.Single().Interactive);
        Assert.False(h.Context.AgentRuns.Single().Attended);
    }

    [Fact]
    public async Task Tick_GatedAgentRunRequested_OpensInteractiveRun()
    {
        using var h = new Harness();
        h.AddAgent(FeatureStatus.Research, gated: true);
        h.AddFeature(FeatureStatus.Research, AutomationLevel.Gated);
        h.Context.Features.Single().RunRequested = true;
        h.Context.SaveChanges();

        await h.Engine().TickAsync();

        Assert.Single(h.Launcher.Launches);
        Assert.True(h.Context.AgentRuns.Single().Interactive);
        Assert.True(h.Context.AgentRuns.Single().Attended);
        Assert.False(h.Context.Features.Single().RunRequested);
    }

    [Fact]
    public async Task Tick_GatedUngatedAgent_RunsAutomatically_InATerminal_Unattended()
    {
        using var h = new Harness();
        h.AddAgent(FeatureStatus.Research);
        h.AddFeature(FeatureStatus.Research, AutomationLevel.Gated);

        await h.Engine().TickAsync();

        Assert.Single(h.Launcher.Launches);
        Assert.All(h.Context.AgentRuns.ToList(), r => Assert.True(r.Interactive));
        Assert.All(h.Context.AgentRuns.ToList(), r => Assert.False(r.Attended));
    }

    [Fact]
    public async Task Tick_FullAutomatic_RunsInATerminal_Unattended()
    {
        using var h = new Harness();
        h.AddAgent(FeatureStatus.Research);
        h.AddFeature(FeatureStatus.Research, AutomationLevel.Full);

        await h.Engine().TickAsync();

        Assert.Single(h.Launcher.Launches);
        Assert.All(h.Context.AgentRuns.ToList(), r => Assert.True(r.Interactive));
        Assert.All(h.Context.AgentRuns.ToList(), r => Assert.False(r.Attended));
    }

    [Fact]
    public async Task Tick_FullBlocked_OneUnattendedBlockedRunPerBlock_FeatureStaysBlocked()
    {
        using var h = new Harness();
        h.AddAgent(FeatureStatus.Blocked);
        var feature = h.AddFeature(FeatureStatus.Research, AutomationLevel.Full);
        new FeatureWorkflow(h.Context, h.Clock).Block(feature.Id, LogAuthor.Operator, "stuck");

        await h.Engine().TickAsync();
        h.Launcher.ExitAll();
        await h.Engine().TickAsync();
        await h.Engine().TickAsync();

        var run = Assert.Single(h.Context.AgentRuns.ToList());
        Assert.Equal(AgentRunKind.Blocked, run.Kind);
        Assert.True(run.Interactive);
        Assert.False(run.Attended);
        Assert.Equal(FeatureStatus.Blocked, h.Context.Features.Single().Status);
    }

    [Fact]
    public async Task Tick_NoneBlocked_WithoutRun_StartsNothing()
    {
        using var h = new Harness();
        h.AddAgent(FeatureStatus.Blocked);
        var feature = h.AddFeature(FeatureStatus.Research, AutomationLevel.None);
        new FeatureWorkflow(h.Context, h.Clock).Block(feature.Id, LogAuthor.Operator, "stuck");

        await h.Engine().TickAsync();

        Assert.Empty(h.Launcher.Launches);
        Assert.Empty(h.Context.AgentRuns);
    }

    [Fact]
    public async Task Tick_NoneBlocked_RunRequested_StartsInteractiveBlockedRun()
    {
        using var h = new Harness();
        h.AddAgent(FeatureStatus.Blocked);
        var feature = h.AddFeature(FeatureStatus.Research, AutomationLevel.None);
        new FeatureWorkflow(h.Context, h.Clock).Block(feature.Id, LogAuthor.Operator, "stuck");
        h.Context.Features.Single().RunRequested = true;
        h.Context.SaveChanges();

        await h.Engine().TickAsync();

        var run = Assert.Single(h.Context.AgentRuns.ToList());
        Assert.Equal(AgentRunKind.Blocked, run.Kind);
        Assert.True(run.Interactive);
        Assert.True(run.Attended);
        Assert.Single(h.Launcher.Launches);
    }

    /// <summary>WI-133 R1.4, TASK-007: an attended Feature run (level None) is launched with no operator-present opening message.</summary>
    [Fact]
    public async Task Launch_FeatureRun_SetsOperatorPresentFalse()
    {
        using var h = new Harness();
        h.AddAgent(FeatureStatus.Planning);
        h.AddFeature(FeatureStatus.Planning, AutomationLevel.None);
        h.Context.Features.Single().RunRequested = true;
        h.Context.SaveChanges();

        await h.Engine().TickAsync();

        Assert.True(h.Context.AgentRuns.Single().Attended);
        Assert.False(Assert.Single(h.Launcher.Launches).OperatorPresent);
    }

    [Fact]
    public async Task Tick_NoneWithoutCopy_RunRequested_AllocatesAndOpensInteractiveRunInOneTick()
    {
        using var h = new Harness();
        h.AddAgent(FeatureStatus.Planning);
        var feature = h.AddFeature(FeatureStatus.Planning, AutomationLevel.None, withRepo: false);
        h.AddRepo(feature.Project, h.Group, "copy");
        h.Context.Features.Single().RunRequested = true;
        h.Context.SaveChanges();

        await h.Engine().TickAsync();

        var loaded = h.Context.Features.Single();
        Assert.NotNull(loaded.RepoId);
        var launch = Assert.Single(h.Launcher.Launches);
        Assert.True(h.Context.AgentRuns.Single().Attended);
        Assert.Equal(Path.Combine(h.Group.Path, "copy"), launch.WorkingDirectory);
    }

    [Fact]
    public async Task Tick_NoneWithoutCopy_NotRequested_GetsNoCopy()
    {
        using var h = new Harness();
        h.AddAgent(FeatureStatus.Planning);
        var feature = h.AddFeature(FeatureStatus.Planning, AutomationLevel.None, withRepo: false);
        h.AddRepo(feature.Project, h.Group, "copy");

        await h.Engine().TickAsync();

        Assert.Null(h.Context.Features.Single().RepoId);
        Assert.Empty(h.Launcher.Launches);
    }

    [Fact]
    public async Task Tick_InteractiveLaunchFails_RunFailedFeatureBlockedWithTerminalReason_NoHeadlessStart()
    {
        using var h = new Harness();
        h.Launcher.Fail = _ => new InvalidOperationException("The interactive terminal could not be opened: gnome-terminal exited with code 1.");
        h.AddAgent(FeatureStatus.Planning);
        h.AddFeature(FeatureStatus.Planning, AutomationLevel.None);
        h.Context.Features.Single().RunRequested = true;
        h.Context.SaveChanges();

        await h.Engine().TickAsync();
        await h.Engine().TickAsync();

        var run = Assert.Single(h.Context.AgentRuns.ToList());
        Assert.Equal(AgentRunOutcome.Failed, run.Outcome);
        Assert.NotNull(run.EndedAt);
        Assert.Empty(h.Launcher.Launches);
        var loaded = h.Context.Features.Single();
        Assert.Equal(FeatureStatus.Blocked, loaded.Status);
        Assert.False(loaded.IsActive);
        Assert.Contains(h.Context.FeatureLogs.ToList(), l => l.Content?.Contains("The interactive terminal could not be opened: gnome-terminal exited with code 1.") == true);
    }

    /// <summary>WI-133 R6.1 (reversed from beta.13): an attended Feature run is timed out and the Feature blocked.</summary>
    [Fact]
    public async Task Housekeeping_AttendedFeatureRun_IsTimedOut_FeatureBlocked()
    {
        using var h = new Harness();
        h.AddAgent(FeatureStatus.Planning);
        h.AddFeature(FeatureStatus.Planning, AutomationLevel.None);
        h.Context.Features.Single().RunRequested = true;
        h.Context.SaveChanges();
        await h.Engine().TickAsync();

        h.Clock.Advance(h.Options.AgentTimeout * 3);
        await h.Engine().TickAsync();
        await h.Engine().TickAsync();

        Assert.Single(h.Launcher.Stopped);
        Assert.Equal(AgentRunOutcome.TimedOut, h.Context.AgentRuns.Single().Outcome);
        Assert.Equal(FeatureStatus.Blocked, h.Context.Features.Single().Status);
    }

    [Fact]
    public async Task Tick_NoAgentForStatus_ReportsAndStartsNothing()
    {
        using var h = new Harness();
        var feature = h.AddFeature(FeatureStatus.Planning, AutomationLevel.Full);

        var report = await h.Engine().TickAsync();

        Assert.Empty(h.Launcher.Launches);
        Assert.Contains(feature.Id, report.NoAgent);
    }

    [Fact]
    public async Task Tick_AgentLimit_StartsOldestFirst()
    {
        using var h = new Harness(maxAgents: 1);
        h.AddAgent(FeatureStatus.Discovery);
        var newer = h.AddFeature(FeatureStatus.Discovery, AutomationLevel.Full);
        var older = h.AddFeature(FeatureStatus.Discovery, AutomationLevel.Full);
        h.Context.Features.Single(f => f.Id == older.Id).StatusChangedAt = h.Clock.UtcNow.AddHours(-2);
        h.Context.Features.Single(f => f.Id == newer.Id).StatusChangedAt = h.Clock.UtcNow.AddHours(-1);
        h.Context.SaveChanges();

        await h.Engine().TickAsync();

        Assert.Single(h.Launcher.Launches);
        Assert.True(h.Context.Features.Single(f => f.Id == older.Id).IsActive);
        Assert.False(h.Context.Features.Single(f => f.Id == newer.Id).IsActive);
    }

    [Fact]
    public async Task Tick_TimedOutRun_IsStoppedAndBlocked()
    {
        using var h = new Harness();
        h.AddAgent(FeatureStatus.Discovery);
        h.AddFeature(FeatureStatus.Discovery, AutomationLevel.Full);
        await h.Engine().TickAsync();

        h.Clock.Advance(TimeSpan.FromMinutes(61));
        await h.Engine().TickAsync();
        await h.Engine().TickAsync();

        Assert.Single(h.Launcher.Stopped);
        var feature = h.Context.Features.Single();
        Assert.Equal(FeatureStatus.Blocked, feature.Status);
        Assert.False(feature.IsActive);
        Assert.Equal(AgentRunOutcome.TimedOut, h.Context.AgentRuns.Single().Outcome);
        Assert.Equal(FeatureStatus.Discovery, h.Context.FeatureLogs.Single(l => l.Type == LogType.Block).Status);
    }

    [Fact]
    public async Task Tick_ExitedWithoutReport_Blocks()
    {
        using var h = new Harness();
        h.AddAgent(FeatureStatus.Discovery);
        h.AddFeature(FeatureStatus.Discovery, AutomationLevel.Full);
        await h.Engine().TickAsync();

        h.Launcher.ExitAll();
        await h.Engine().TickAsync();

        Assert.Equal(FeatureStatus.Blocked, h.Context.Features.Single().Status);
        Assert.Equal(AgentRunOutcome.Failed, h.Context.AgentRuns.Single().Outcome);
    }

    [Fact]
    public async Task Tick_DeadProcess_IsReleasedAtStartup()
    {
        using var h = new Harness();
        h.AddAgent(FeatureStatus.Discovery, gated: true);
        h.AddFeature(FeatureStatus.Discovery, AutomationLevel.Gated);
        h.Context.Features.Single().RunRequested = true;
        h.Context.SaveChanges();
        await h.Engine().TickAsync();

        h.Launcher.ExitAll();
        await h.Engine().TickAsync(startup: true);

        var feature = h.Context.Features.Single();
        Assert.Equal(FeatureStatus.Discovery, feature.Status);
        Assert.False(feature.IsActive);
        Assert.Equal(AgentRunOutcome.Released, h.Context.AgentRuns.Single().Outcome);
        Assert.Contains(h.Context.FeatureLogs, l => l.Type == LogType.Comment && l.Content!.Contains("released"));
    }

    [Fact]
    public async Task Tick_ReportedRun_IsClosedWhenProcessExits()
    {
        using var h = new Harness();
        h.AddAgent(FeatureStatus.Discovery);
        h.AddFeature(FeatureStatus.Discovery, AutomationLevel.Full);
        await h.Engine().TickAsync();
        var run = h.Context.AgentRuns.Single();
        new AgentRunReporter(h.Context, h.Clock).Complete(run.Id, "done");

        h.Launcher.ExitAll();
        await h.Engine().TickAsync();

        var closed = h.Context.AgentRuns.Single(r => r.Id == run.Id);
        Assert.NotNull(closed.EndedAt);
        Assert.Equal(AgentRunOutcome.Completed, closed.Outcome);
        Assert.Equal(FeatureStatus.Clarification, h.Context.Features.Single().Status);
    }

    [Fact]
    public async Task Tick_BlockedAgent_RunsOncePerBlock()
    {
        using var h = new Harness();
        h.AddAgent(FeatureStatus.Blocked);
        var feature = h.AddFeature(FeatureStatus.Research, AutomationLevel.Full);
        new FeatureWorkflow(h.Context, h.Clock).Block(feature.Id, LogAuthor.Operator, "stuck");

        await h.Engine().TickAsync();
        Assert.Single(h.Launcher.Launches);
        var run = h.Context.AgentRuns.Single();
        Assert.Equal(AgentRunKind.Blocked, run.Kind);
        new AgentRunReporter(h.Context, h.Clock).Comment(run.Id, "cannot resolve without the operator");
        h.Launcher.ExitAll();

        await h.Engine().TickAsync();
        await h.Engine().TickAsync();

        Assert.Single(h.Launcher.Launches);
        Assert.Equal(FeatureStatus.Blocked, h.Context.Features.Single().Status);
    }

    /// <summary>WI-133 TASK-010: a resolver records the Block entry and original stage it was started for.</summary>
    [Fact]
    public async Task StartBlockedRun_StoresBlockEntryIdAndOriginalStageInPayload()
    {
        using var h = new Harness();
        h.AddAgent(FeatureStatus.Blocked);
        var feature = h.AddFeature(FeatureStatus.Research, AutomationLevel.Full);
        new FeatureWorkflow(h.Context, h.Clock).Block(feature.Id, LogAuthor.Operator, "stuck");
        var block = h.Context.FeatureLogs.Single(l => l.Type == LogType.Block);

        await h.Engine().TickAsync();

        var payload = ResolverPayload.FromJson(h.Context.AgentRuns.Single().Payload);
        Assert.NotNull(payload);
        Assert.Equal(block.Id, payload.BlockEntryId);
        Assert.Equal(block.LogDate, payload.BlockedAt);
        Assert.Equal(FeatureStatus.Research, payload.OriginalStage);
    }

    /// <summary>WI-133 R3.5 (guard): one resolver per Feature, however many passes the loop makes while it runs.</summary>
    [Fact]
    public async Task Tick_TwoBlockedCandidates_SameFeature_StartsOneResolver()
    {
        using var h = new Harness(maxAgents: 4);
        h.AddAgent(FeatureStatus.Blocked);
        var feature = h.AddFeature(FeatureStatus.Research, AutomationLevel.Full);
        new FeatureWorkflow(h.Context, h.Clock).Block(feature.Id, LogAuthor.Operator, "stuck");

        await h.Engine().TickAsync();
        await h.Engine().TickAsync();
        await h.Engine().TickAsync();

        Assert.Single(h.Launcher.Launches);
        Assert.Single(h.Context.AgentRuns.Where(r => r.EndedAt == null));
    }

    [Fact]
    public async Task Tick_ReadyWorkItem_StartsWorkInit()
    {
        using var h = new Harness();
        h.Options.BuiltInAgents = new BuiltInAgentChoice("Claude Code", "opus", null);
        var item = new WorkItemWorkflow(h.Context, h.Clock).Create(new WorkItem { Name = "New", AutomationLevel = AutomationLevel.Full });
        var project = new Project { Name = "Api", RemoteRepoUrl = "https://example.test/api" };
        h.Context.Projects.Add(project);
        h.Context.SaveChanges();
        new WorkItemProjectWorkflow(h.Context, h.Clock).Add(item.Id, project.Id, writes: true);
        Assert.True(new WorkItemWorkflow(h.Context, h.Clock).MarkReady(item.Id).Ok);

        await h.Engine().TickAsync();
        await h.Engine().TickAsync();

        var launch = Assert.Single(h.Launcher.Launches);
        Assert.Contains(item.Id.ToString(), File.ReadAllText(launch.PromptFile));
        Assert.Equal(AgentRunKind.WorkInit, h.Context.AgentRuns.Single().Kind);
    }

    [Fact]
    public async Task Tick_UnapprovedWorkItem_IsIgnored()
    {
        using var h = new Harness();
        h.Options.BuiltInAgents = new BuiltInAgentChoice("Claude Code", "opus", null);
        new WorkItemWorkflow(h.Context, h.Clock).Create(new WorkItem { Name = "New" });

        await h.Engine().TickAsync();

        Assert.Empty(h.Launcher.Launches);
    }

    [Fact]
    public async Task Tick_ApprovalWithPr_StartsEachActiveReviewAgentOnce()
    {
        using var h = new Harness();
        var feature = h.AddFeature(FeatureStatus.Approval, AutomationLevel.None);
        h.Context.Features.Single().PullRequestUrl = "https://github.com/o/r/pull/1";
        h.Context.ReviewAgents.Add(new ReviewAgent { Name = "Security", System = h.System, Model = h.Model, Active = true });
        h.Context.ReviewAgents.Add(new ReviewAgent { Name = "Style", System = h.System, Model = h.Model, Active = true });
        h.Context.ReviewAgents.Add(new ReviewAgent { Name = "Off", System = h.System, Model = h.Model, Active = false });
        h.Context.SaveChanges();

        await h.PollAsync(feature);
        await h.Engine().TickAsync();
        foreach (var run in h.Context.AgentRuns.ToList())
        {
            new AgentRunReporter(h.Context, h.Clock).Comment(run.Id, "looks fine");
        }

        h.Launcher.ExitAll();
        await h.Engine().TickAsync();

        Assert.Equal(2, h.Launcher.Launches.Count);
        Assert.All(h.Context.AgentRuns, r => Assert.Equal(AgentRunKind.Review, r.Kind));
        Assert.Equal(FeatureStatus.Approval, h.Context.Features.Single(f => f.Id == feature.Id).Status);
    }

    [Fact]
    public async Task Tick_ImplementationCompleted_CreatesPrAndMovesToApproval()
    {
        using var h = new Harness();
        h.AddAgent(FeatureStatus.Implementation);
        h.AddFeature(FeatureStatus.Implementation, AutomationLevel.Full);
        await h.Engine().TickAsync();
        var run = h.Context.AgentRuns.Single();
        new AgentRunReporter(h.Context, h.Clock).CompleteImplementation(run.Id, "[WI-1] - Core", "Body", "user/feature/wi-1-core");
        h.Launcher.ExitAll();
        h.Shell.Enqueue(0, "https://github.com/o/r/pull/7\n");

        await h.Engine().TickAsync();

        var feature = h.Context.Features.Single();
        Assert.Equal(FeatureStatus.Approval, feature.Status);
        Assert.Equal("https://github.com/o/r/pull/7", feature.PullRequestUrl);
        Assert.Equal("user/feature/wi-1-core", feature.Branch);
        Assert.Contains("gh pr create", h.Shell.Calls.Single().Command);
        Assert.Contains("--head 'user/feature/wi-1-core'", h.Shell.Calls.Single().Command);
    }

    [Fact]
    public async Task Tick_UnblockedPrFailure_RetriesPrWithoutAgent()
    {
        using var h = new Harness();
        h.AddAgent(FeatureStatus.Implementation);
        h.AddFeature(FeatureStatus.Implementation, AutomationLevel.Full);
        await h.Engine().TickAsync();
        var run = h.Context.AgentRuns.Single();
        new AgentRunReporter(h.Context, h.Clock).CompleteImplementation(run.Id, "[WI-1] - Core", "Body", null);
        h.Launcher.ExitAll();
        h.Shell.Enqueue(1, "", "gh: not logged in");

        await h.Engine().TickAsync();
        var feature = h.Context.Features.Single();
        Assert.Equal(FeatureStatus.Blocked, feature.Status);
        Assert.Contains(h.Context.FeatureLogs, l => l.Type == LogType.Block && l.Content!.Contains("not logged in"));

        new FeatureWorkflow(h.Context, h.Clock).Unblock(feature.Id, null);
        h.Shell.Enqueue(0, "https://github.com/o/r/pull/8");
        await h.Engine().TickAsync();

        Assert.Single(h.Launcher.Launches);
        Assert.Equal(FeatureStatus.Approval, h.Context.Features.Single().Status);
        Assert.Equal(2, h.Shell.Calls.Count);
    }

    [Fact]
    public async Task Tick_AssignsInitPlanOnceIdleFeatureReleasesTheOnlyCopy()
    {
        using var h = new Harness();
        var idle = h.AddFeature(FeatureStatus.Implementation, AutomationLevel.None);
        var project = h.Context.Projects.Single();
        var waiting = new WorkItem { Name = "Waiting", Number = 50, Status = WorkItemStatus.Ready, AutomationLevel = AutomationLevel.Full };
        waiting.InitPlan = new WorkInitPlan([new WorkInitProject(project.Id, true)], [new WorkInitFeature(project.Id, "New work", "d", "# spec")]).ToJson();
        h.Context.WorkItems.Add(waiting);
        h.Context.SaveChanges();

        await h.Engine().TickAsync();
        Assert.Empty(h.Context.Features.Where(f => f.WorkItemId == waiting.Id));

        SchemaUpgrader.Upgrade(h.Context, 4);
        await h.Engine().TickAsync();

        Assert.Null(h.Context.Features.Single(f => f.Id == idle.Id).RepoId);
        var created = Assert.Single(h.Context.Features.Where(f => f.WorkItemId == waiting.Id));
        Assert.NotNull(created.RepoId);
        Assert.Equal(WorkItemStatus.InProgress, h.Context.WorkItems.Single(w => w.Id == waiting.Id).Status);
    }

    [Fact]
    public async Task Tick_ReturnedFeatureWithPr_EditsExistingPr()
    {
        using var h = new Harness();
        h.AddAgent(FeatureStatus.Implementation);
        h.AddFeature(FeatureStatus.Implementation, AutomationLevel.Full);
        h.Context.Features.Single().PullRequestUrl = "https://github.com/o/r/pull/9";
        h.Context.SaveChanges();
        await h.Engine().TickAsync();
        new AgentRunReporter(h.Context, h.Clock).CompleteImplementation(h.Context.AgentRuns.Single().Id, "[WI-1] - Core v2", "Body", null);
        h.Launcher.ExitAll();

        await h.Engine().TickAsync();

        Assert.Contains("gh pr edit", h.Shell.Calls.Single().Command);
        Assert.Equal(FeatureStatus.Approval, h.Context.Features.Single().Status);
    }

    [Fact]
    public async Task WorkInit_AgentExitsWithoutReporting_LastErrorHasExitCodeFromTheExitMarker()
    {
        using var h = new Harness();
        h.Options.BuiltInAgents = new BuiltInAgentChoice("Claude Code", "opus", null);
        var item = new WorkItemWorkflow(h.Context, h.Clock).Create(new WorkItem { Name = "New", AutomationLevel = AutomationLevel.Full });
        var project = new Project { Name = "Api", RemoteRepoUrl = "https://example.test/api" };
        h.Context.Projects.Add(project);
        h.Context.SaveChanges();
        new WorkItemProjectWorkflow(h.Context, h.Clock).Add(item.Id, project.Id, writes: true);
        Assert.True(new WorkItemWorkflow(h.Context, h.Clock).MarkReady(item.Id).Ok);
        await h.Engine().TickAsync();
        await h.Engine().TickAsync();
        var launch = Assert.Single(h.Launcher.Launches);
        File.WriteAllLines(launch.LogFile, ["$ claude --dangerously-skip-permissions", "[interactive session in a console window; output is not captured here]"]);
        File.WriteAllText(Path.ChangeExtension(launch.LogFile, ".exit"), "127\n");

        h.Launcher.ExitAll();
        await h.Engine().TickAsync();

        var error = h.Context.WorkItems.Single(w => w.Id == item.Id).LastError!;
        Assert.StartsWith("WorkInit failed (exit 127):", error);
        Assert.DoesNotContain("interactive session", error);
        Assert.DoesNotContain("$ claude", error);
        Assert.Contains(h.Log.Entries, e => e.Level == Microsoft.Extensions.Logging.LogLevel.Error && e.Message.Contains("exit 127"));
    }

    [Fact]
    public async Task Tick_BuiltInAgentUnresolved_LogsErrorAndRequestsRescan()
    {
        using var h = new Harness();
        h.Options.BuiltInAgents = new BuiltInAgentChoice("Missing Agent", "opus", null);
        var item = new WorkItemWorkflow(h.Context, h.Clock).Create(new WorkItem { Name = "New", AutomationLevel = AutomationLevel.Full });
        var project = new Project { Name = "Api", RemoteRepoUrl = "https://example.test/api" };
        h.Context.Projects.Add(project);
        h.Context.SaveChanges();
        new WorkItemProjectWorkflow(h.Context, h.Clock).Add(item.Id, project.Id, writes: true);
        Assert.True(new WorkItemWorkflow(h.Context, h.Clock).MarkReady(item.Id).Ok);

        var report = await h.Engine().TickAsync();

        Assert.True(report.RescanAgents);
        Assert.Contains(h.Log.Entries, e => e.Level == Microsoft.Extensions.Logging.LogLevel.Error && e.Message.Contains("Missing Agent"));
    }

    private static (WorkItem Item, Project Project) ReadyAdoItem(Harness h, bool ready = true)
    {
        h.Options.BuiltInAgents = new BuiltInAgentChoice("Claude Code", "opus", null);
        var item = new WorkItemWorkflow(h.Context, h.Clock).Create(new WorkItem { Name = "New", System = WorkItemSystem.ADO, ExternalId = "42", AutomationLevel = AutomationLevel.Full });
        var project = new Project { Name = "Api", RemoteRepoUrl = "https://example.test/api" };
        h.Context.Projects.Add(project);
        h.Context.SaveChanges();
        new WorkItemProjectWorkflow(h.Context, h.Clock).Add(item.Id, project.Id, writes: true);
        if (ready)
        {
            Assert.True(new WorkItemWorkflow(h.Context, h.Clock).MarkReady(item.Id).Ok);
        }

        return (item, project);
    }

    [Fact]
    public async Task WorkInit_Unattended_PromptSaysFailFastWithAuthRequired()
    {
        using var h = new Harness();
        var (item, _) = ReadyAdoItem(h);

        await h.Engine().TickAsync();

        var launch = Assert.Single(h.Launcher.Launches);
        Assert.False(h.Context.AgentRuns.Single().Attended);
        var prompt = File.ReadAllText(launch.PromptFile);
        Assert.Contains("You are running unattended", prompt);
        Assert.Contains("\"authRequired\": true", prompt);
        Assert.Contains($"/api/runs/{h.Context.AgentRuns.Single().Id}/fail", prompt);
    }

    [Fact]
    public async Task WorkInit_FailWithAuthRequired_ThenInteractiveRerun_OpensTerminalWithSamePrompt()
    {
        using var h = new Harness();
        var (item, _) = ReadyAdoItem(h);
        await h.Engine().TickAsync();
        var first = h.Context.AgentRuns.Single();

        Assert.True(new AgentRunReporter(h.Context, h.Clock).Fail(first.Id, "The Azure DevOps MCP needs a browser login.", authRequired: true).Ok);
        await h.Engine().TickAsync();

        var failed = h.Context.WorkItems.Single(w => w.Id == item.Id);
        Assert.Equal(WorkItemStatus.Unapproved, failed.Status);
        Assert.Contains("interactive sign-in", failed.LastError);
        var failure = WorkInitFailure.Last(h.Context, failed);
        Assert.NotNull(failure);
        Assert.True(failure.AuthRequired);

        var result = h.Engine().StartWorkInitInteractive(item.Id);

        Assert.True(result.Ok, result.Error);
        Assert.Equal(2, h.Launcher.Launches.Count);
        var unattended = h.Launcher.Launches[0];
        var interactive = h.Launcher.Launches[1];
        var run = h.Context.AgentRuns.Single(r => r.Id != first.Id);
        Assert.True(run.Interactive);
        Assert.True(run.Attended);
        Assert.Equal(AgentRunKind.WorkInit, run.Kind);
        var refreshed = h.Context.WorkItems.Single(w => w.Id == item.Id);
        Assert.Equal(WorkItemStatus.Ready, refreshed.Status);
        Assert.Null(refreshed.LastError);
        Assert.Null(WorkInitFailure.Last(h.Context, refreshed));

        // The same prompt, apart from the run ID and the sign-in paragraph.
        var before = File.ReadAllText(unattended.PromptFile).Replace(first.Id.ToString(), "RUN");
        var after = File.ReadAllText(interactive.PromptFile).Replace(run.Id.ToString(), "RUN");
        Assert.Contains("ask the operator to complete it here", after);
        Assert.DoesNotContain("You are running unattended", after);
        Assert.Equal(
            before.Replace(AgentPromptBuilder.TrackerSignIn(new AgentRun { Id = first.Id }).Replace(first.Id.ToString(), "RUN"), "SIGN-IN")
                .Replace(AgentPromptBuilder.SessionLine(new AgentRun { Kind = AgentRunKind.WorkInit }), "SESSION"),
            after.Replace(AgentPromptBuilder.TrackerSignIn(new AgentRun { Attended = true }), "SIGN-IN")
                .Replace(AgentPromptBuilder.SessionLine(new AgentRun { Kind = AgentRunKind.WorkInit, Attended = true }), "SESSION"));
        Assert.False(unattended.OperatorPresent);
        Assert.True(interactive.OperatorPresent);

        // The loop does not start a second, unattended Init while the interactive one is open.
        await h.Engine().TickAsync();
        Assert.Equal(2, h.Launcher.Launches.Count);
    }

    [Fact]
    public async Task WorkInit_Interactive_RefusedWhileRunningOrWithoutProjects()
    {
        using var h = new Harness();
        var (item, _) = ReadyAdoItem(h);
        await h.Engine().TickAsync();

        Assert.False(h.Engine().StartWorkInitInteractive(item.Id).Ok);
        Assert.Single(h.Launcher.Launches);

        var bare = new WorkItemWorkflow(h.Context, h.Clock).Create(new WorkItem { Name = "Bare", System = WorkItemSystem.ADO });
        var refused = h.Engine().StartWorkInitInteractive(bare.Id);
        Assert.False(refused.Ok);
        Assert.Equal(WorkItemWorkflow.NoProjects, refused.Error);
    }

    [Fact]
    public async Task WorkInit_LaunchThrows_StampsLastErrorAt()
    {
        using var h = new Harness();
        h.Launcher.Fail = _ => new InvalidOperationException("no shell");
        var (item, _) = ReadyAdoItem(h);

        await h.Engine().TickAsync();

        var failed = h.Context.WorkItems.Single(w => w.Id == item.Id);
        Assert.Contains("no shell", failed.LastError);
        Assert.Equal(h.Clock.UtcNow, failed.LastErrorAt);
    }

    [Fact]
    public async Task WorkInit_InteractiveStart_ClearsLastErrorAndTime()
    {
        using var h = new Harness();
        var (item, _) = ReadyAdoItem(h);
        await h.Engine().TickAsync();
        new AgentRunReporter(h.Context, h.Clock).Fail(h.Context.AgentRuns.Single().Id, "Sign-in needed.", authRequired: true);
        await h.Engine().TickAsync();

        Assert.True(h.Engine().StartWorkInitInteractive(item.Id).Ok);

        var refreshed = h.Context.WorkItems.Single(w => w.Id == item.Id);
        Assert.Null(refreshed.LastError);
        Assert.Null(refreshed.LastErrorAt);
    }

    [Fact]
    public async Task WorkInit_PlainFailure_OffersRerunWithoutAuthFlag()
    {
        using var h = new Harness();
        var (item, _) = ReadyAdoItem(h);
        await h.Engine().TickAsync();
        var run = h.Context.AgentRuns.Single();

        new AgentRunReporter(h.Context, h.Clock).Fail(run.Id, "No such work item.");
        await h.Engine().TickAsync();

        var failure = WorkInitFailure.Last(h.Context, h.Context.WorkItems.Single(w => w.Id == item.Id));
        Assert.NotNull(failure);
        Assert.False(failure.AuthRequired);
        Assert.Equal("WorkInit failed: No such work item.", h.Context.WorkItems.Single(w => w.Id == item.Id).LastError);
    }

    private (Feature Done, Feature Waiting, Repo Repo) CompletedCopyWithWaitingWork(Harness h)
    {
        var done = h.AddFeature(FeatureStatus.Approval, AutomationLevel.None);
        done.Branch = "john/feature/done";
        h.Context.SaveChanges();
        var repo = h.Context.Repos.Single(r => r.Id == done.RepoId);
        h.Git.Branches[WorkingCopyAllocator.PathOf(repo)] = "john/feature/done";
        var waitingItem = new WorkItem { Name = "Waiting", Number = 90, Status = WorkItemStatus.InProgress, AutomationLevel = AutomationLevel.Full };
        waitingItem.Projects.Add(new WorkItemProject { ProjectId = done.ProjectId, Writes = true });
        var waiting = new Feature { Name = "Waiting", Status = FeatureStatus.Discovery, ProjectId = done.ProjectId, WorkItem = waitingItem };
        h.Context.Features.Add(waiting);
        h.Context.SaveChanges();
        new FeatureWorkflow(h.Context, h.Clock).CompleteFromApproval(done.Id, pullRequestMerged: true, confirmed: false);
        return (done, waiting, repo);
    }

    [Fact]
    public async Task Tick_CompletedFeature_RecyclesCopy_ThenAllocatesIt()
    {
        using var h = new Harness();
        var (_, waiting, repo) = CompletedCopyWithWaitingWork(h);

        await h.Engine().TickAsync();

        Assert.Equal(RepoCleanupStatus.None, h.Context.Repos.Single(r => r.Id == repo.Id).CleanupStatus);
        Assert.Equal(repo.Id, h.Context.Features.Single(f => f.Id == waiting.Id).RepoId);
    }

    [Fact]
    public async Task Tick_FailedPull_CopyNotAllocated_NextTickEither()
    {
        using var h = new Harness();
        var (_, waiting, repo) = CompletedCopyWithWaitingWork(h);
        h.Git.ResetOutcomes[WorkingCopyAllocator.PathOf(repo)] = GitSyncOutcome.PullFailed;

        var first = await h.Engine().TickAsync();
        h.Clock.Advance(TimeSpan.FromMinutes(1));
        var second = await h.Engine().TickAsync();

        Assert.Equal(RepoCleanupStatus.Failed, h.Context.Repos.Single(r => r.Id == repo.Id).CleanupStatus);
        Assert.Null(h.Context.Features.Single(f => f.Id == waiting.Id).RepoId);
        Assert.Contains(second.WaitReasons[waiting.WorkItemId], b => b.Reason == CopyBlockReason.CleanupFailed);
        Assert.Single(first.CleanupFailures);
        Assert.Single(h.Log.Entries, e => e.Message.Contains("could not return", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Tick_SharedCopy_StaysReserved()
    {
        using var h = new Harness();
        var first = h.AddFeature(FeatureStatus.Approval, AutomationLevel.None);
        first.Branch = "john/feature/shared";
        var sibling = new Feature { Name = "Sibling", Status = FeatureStatus.Approval, ProjectId = first.ProjectId, WorkItemId = first.WorkItemId, RepoId = first.RepoId };
        h.Context.Features.Add(sibling);
        h.Context.SaveChanges();
        h.Git.Branches[WorkingCopyAllocator.PathOf(h.Context.Repos.Single())] = "john/feature/shared";
        new FeatureWorkflow(h.Context, h.Clock).CompleteFromApproval(first.Id, true, false);

        await h.Engine().TickAsync();

        Assert.Empty(h.Git.Resets);
        Assert.Equal(RepoCleanupStatus.None, h.Context.Repos.Single().CleanupStatus);
        Assert.Equal(first.RepoId, h.Context.Features.Single(f => f.Id == sibling.Id).RepoId);
    }

    private Feature BlockedWithoutCopy(Harness h, AutomationLevel automation = AutomationLevel.Full)
    {
        h.AddAgent(FeatureStatus.Blocked);
        h.AddAgent(FeatureStatus.Research);
        var feature = h.AddFeature(FeatureStatus.Research, automation, withRepo: false);
        h.AddRepo(h.Context.Projects.Single(p => p.Id == feature.ProjectId), h.Group, "free");
        new FeatureWorkflow(h.Context, h.Clock).Block(feature.Id, LogAuthor.Operator, "Working copy was reset by the operator; Unblock to resume.");
        return feature;
    }

    [Fact]
    public async Task Tick_BlockedFeatureWithoutCopy_FullAutomation_NotAllocatedOrRun()
    {
        using var h = new Harness();
        var feature = BlockedWithoutCopy(h);

        var first = await h.Engine().TickAsync();
        var second = await h.Engine().TickAsync();

        Assert.Null(h.Context.Features.Single(f => f.Id == feature.Id).RepoId);
        Assert.Empty(h.Launcher.Launches);
        Assert.DoesNotContain(feature.Id, first.WaitingForCopy);
        Assert.DoesNotContain(feature.Id, second.WaitingForCopy);
    }

    [Fact]
    public async Task Tick_BlockedFeatureWithoutCopy_AfterUnblock_AllocatedAndRun()
    {
        using var h = new Harness();
        var feature = BlockedWithoutCopy(h);
        await h.Engine().TickAsync();

        new FeatureWorkflow(h.Context, h.Clock).Unblock(feature.Id, null);
        await h.Engine().TickAsync();

        var loaded = h.Context.Features.Single(f => f.Id == feature.Id);
        Assert.NotNull(loaded.RepoId);
        Assert.Equal(FeatureStatus.Research, loaded.Status);
        Assert.Single(h.Launcher.Launches);
    }

    [Fact]
    public async Task Tick_BlockedFeatureWithoutCopy_RunRequested_IsAllocated()
    {
        using var h = new Harness();
        var feature = BlockedWithoutCopy(h);
        h.Context.Features.Single(f => f.Id == feature.Id).RunRequested = true;
        h.Context.SaveChanges();

        await h.Engine().TickAsync();

        Assert.NotNull(h.Context.Features.Single(f => f.Id == feature.Id).RepoId);
        Assert.Equal(AgentRunKind.Blocked, Assert.Single(h.Context.AgentRuns.ToList()).Kind);
    }

    [Fact]
    public async Task Tick_FeatureOnQuarantinedCopy_NoAutomaticRun()
    {
        using var h = new Harness();
        h.AddAgent(FeatureStatus.Research);
        var feature = h.AddFeature(FeatureStatus.Research, AutomationLevel.Full);
        var repo = h.Context.Repos.Single(r => r.Id == feature.RepoId);
        RepoCleanup.MarkFailed(repo, "the stopped agent left uncommitted changes", h.Clock.UtcNow);
        h.Context.SaveChanges();

        await h.Engine().TickAsync();
        var before = h.Launcher.Launches.Count;
        h.Context.Features.Single(f => f.Id == feature.Id).RunRequested = true;
        h.Context.SaveChanges();
        await h.Engine().TickAsync();

        Assert.Equal(0, before);
        Assert.Single(h.Launcher.Launches);
    }

    [Fact]
    public async Task Tick_SiblingOnSharedCopyAfterCompletion_KeepsRunning()
    {
        using var h = new Harness();
        h.AddAgent(FeatureStatus.Research);
        var done = h.AddFeature(FeatureStatus.Approval, AutomationLevel.Full);
        done.Branch = "john/feature/shared";
        var sibling = new Feature { Name = "Sibling", Status = FeatureStatus.Research, ProjectId = done.ProjectId, WorkItemId = done.WorkItemId, RepoId = done.RepoId, Branch = "john/feature/shared" };
        h.Context.Features.Add(sibling);
        h.Context.SaveChanges();
        var path = WorkingCopyAllocator.PathOf(h.Context.Repos.Single());
        h.Git.Branches[path] = "john/feature/shared";
        var workflow = new FeatureWorkflow(h.Context, h.Clock);
        workflow.CompleteFromApproval(done.Id, true, false);

        await h.Engine().TickAsync();
        h.Launcher.ExitAll();
        var run = h.Context.AgentRuns.Single();
        new AgentRunReporter(h.Context, h.Clock).Complete(run.Id, "researched");
        await h.Engine().TickAsync();
        var startedForSibling = h.Context.AgentRuns.Count(r => r.FeatureId == sibling.Id);
        var loaded = h.Context.Features.Single(f => f.Id == sibling.Id);
        loaded.Status = FeatureStatus.Approval;
        h.Context.SaveChanges();
        workflow.CompleteFromApproval(sibling.Id, true, false);
        await h.Engine().TickAsync();

        Assert.Equal(1, startedForSibling);
        Assert.Contains(h.Git.Resets, r => r.Path == path);
        Assert.Equal(RepoCleanupStatus.None, h.Context.Repos.Single().CleanupStatus);
    }

    [Fact]
    public async Task Tick_Review_SkipsQuarantinedPrCopy()
    {
        using var h = new Harness();
        var feature = h.AddFeature(FeatureStatus.Approval, AutomationLevel.None);
        h.Context.Features.Single().PullRequestUrl = "https://github.com/o/r/pull/1";
        var prGroup = new RepoGroup { Name = "PR", Path = Path.Combine(h.Directory.Path, "pr"), ForPrs = true, SortOrder = 5 };
        var project = h.Context.Projects.Single(p => p.Id == feature.ProjectId);
        var broken = new Repo { Project = project, RepoGroup = prGroup, FolderName = "pr1", CleanupStatus = RepoCleanupStatus.Failed, CleanupError = "diverged", CleanupAt = h.Clock.UtcNow };
        var free = new Repo { Project = project, RepoGroup = prGroup, FolderName = "pr2" };
        h.Context.Repos.AddRange(broken, free);
        h.Context.ReviewAgents.Add(new ReviewAgent { Name = "Security", System = h.System, Model = h.Model, Active = true });
        h.Context.SaveChanges();

        await h.PollAsync(feature);
        await h.Engine().TickAsync();

        Assert.Equal(WorkingCopyAllocator.PathOf(free), Assert.Single(h.Launcher.Launches).WorkingDirectory);
    }

    [Fact]
    public async Task Tick_ManuallyApprovedFeatureWithPendingPr_CreatesNoPullRequest()
    {
        using var h = new Harness();
        h.AddAgent(FeatureStatus.Implementation);
        var feature = h.AddFeature(FeatureStatus.Implementation, AutomationLevel.Full);
        await h.Engine().TickAsync();
        var run = h.Context.AgentRuns.Single();
        new AgentRunReporter(h.Context, h.Clock).CompleteImplementation(run.Id, "[WI-1] - Core", "Body", "user/feature/wi-1-core");
        h.Launcher.ExitAll();
        new FeatureWorkflow(h.Context, h.Clock).ManualMove(feature.Id, FeatureStatus.Approval, false, false, confirmed: true);

        await h.Engine().TickAsync();

        Assert.Empty(h.Shell.Calls);
        Assert.Equal(FeatureStatus.Approval, h.Context.Features.Single().Status);
    }

    [Fact]
    public async Task Tick_ManualCompleteFromImplementation_RecyclesCopy()
    {
        using var h = new Harness();
        var feature = h.AddFeature(FeatureStatus.Implementation, AutomationLevel.None);
        feature.Branch = "john/feature/manual";
        h.Context.SaveChanges();
        var path = WorkingCopyAllocator.PathOf(h.Context.Repos.Single());
        h.Git.Branches[path] = "john/feature/manual";
        new FeatureWorkflow(h.Context, h.Clock).ManualMove(feature.Id, FeatureStatus.Complete, false, false, confirmed: true);

        await h.Engine().TickAsync();

        Assert.Equal([(path, "main")], h.Git.Resets);
        Assert.Equal(RepoCleanupStatus.None, h.Context.Repos.Single().CleanupStatus);
    }
    private static WorkItem AddInitPlan(Harness h, Project project, int number = 60)
    {
        var item = new WorkItem { Name = "Planned " + number, Number = number, Status = WorkItemStatus.Ready, AutomationLevel = AutomationLevel.None };
        item.Projects.Add(new WorkItemProject { ProjectId = project.Id, Writes = true });
        item.InitPlan = new WorkInitPlan([new WorkInitProject(project.Id, true)], [new WorkInitFeature(project.Id, "New work", "d", "# spec")]).ToJson();
        h.Context.WorkItems.Add(item);
        h.Context.SaveChanges();
        return item;
    }

    /// <summary>PR #16 review: the Work Init pre-save re-check refuses a group locked after FindGroup chose it.</summary>
    [Fact]
    public async Task AssignInitPlansRecheckRefusesGroupLockedAfterFindGroup()
    {
        using var h = new Harness();
        var project = new Project { Name = "Api", RemoteRepoUrl = "https://example.test/api" };
        h.AddRepo(project, h.Group, "api");
        h.Context.SaveChanges();
        var item = AddInitPlan(h, project, 61);
        var locked = false;
        h.Git.OnIsDirty = _ =>
        {
            if (locked)
            {
                return;
            }

            locked = true;
            using var second = h.Directory.CreateContext();
            second.RepoGroups.Single(g => g.Id == h.Group.Id).IsLocked = true;
            second.SaveChanges();
        };

        var report = await h.Engine().TickAsync();

        Assert.True(locked);
        Assert.Empty(h.Context.Features.Where(f => f.WorkItemId == item.Id));
        Assert.NotNull(h.Context.WorkItems.Single(w => w.Id == item.Id).InitPlan);
        Assert.Contains(item.Id, report.WaitingForRepoGroup);
        Assert.Contains(report.WaitReasons[item.Id], b => b.Reason == CopyBlockReason.GroupLocked);
    }

    [Fact]
    public async Task AssignInitPlansSkipsLockedGroup()
    {
        using var h = new Harness();
        var project = new Project { Name = "Api", RemoteRepoUrl = "https://example.test/api" };
        var second = new RepoGroup { Name = "B", Path = Path.Combine(h.Directory.Path, "groupB"), SortOrder = 2 };
        h.AddRepo(project, h.Group, "api");
        var free = h.AddRepo(project, second, "api");
        h.Group.IsLocked = true;
        h.Context.SaveChanges();
        var item = AddInitPlan(h, project);

        await h.Engine().TickAsync();

        var created = Assert.Single(h.Context.Features.Where(f => f.WorkItemId == item.Id));
        Assert.Equal(free.Id, created.RepoId);
    }

    [Fact]
    public async Task NoEligibleGroupKeepsExistingWaitingBehaviour()
    {
        using var h = new Harness();
        var project = new Project { Name = "Api", RemoteRepoUrl = "https://example.test/api" };
        var second = new RepoGroup { Name = "B", Path = Path.Combine(h.Directory.Path, "groupB"), SortOrder = 2, IsLocked = true };
        h.AddRepo(project, h.Group, "api");
        h.AddRepo(project, second, "api");
        h.Group.IsLocked = true;
        h.Context.SaveChanges();
        var item = AddInitPlan(h, project);

        var report = await h.Engine().TickAsync();

        Assert.Contains(item.Id, report.WaitingForRepoGroup);
        Assert.Equal(["A", "B"], report.WaitReasons[item.Id].Where(b => b.Reason == CopyBlockReason.GroupLocked).Select(b => b.GroupName));
        Assert.Empty(h.Context.Features.Where(f => f.WorkItemId == item.Id));
        Assert.NotNull(h.Context.WorkItems.Single(w => w.Id == item.Id).InitPlan);
    }

    [Fact]
    public async Task ReviewDirectorySkipsLockedForPrsGroup()
    {
        using var h = new Harness();
        var feature = h.AddFeature(FeatureStatus.Approval, AutomationLevel.None);
        h.Context.Features.Single().PullRequestUrl = "https://github.com/o/r/pull/1";
        var prGroup = new RepoGroup { Name = "PR", Path = Path.Combine(h.Directory.Path, "pr"), ForPrs = true, SortOrder = 5, IsLocked = true };
        var project = h.Context.Projects.Single(p => p.Id == feature.ProjectId);
        h.Context.Repos.Add(new Repo { Project = project, RepoGroup = prGroup, FolderName = "pr1" });
        h.Context.ReviewAgents.Add(new ReviewAgent { Name = "Security", System = h.System, Model = h.Model, Active = true });
        h.Context.SaveChanges();

        await h.PollAsync(feature);
        await h.Engine().TickAsync();

        var own = WorkingCopyAllocator.PathOf(h.Context.Repos.Single(r => r.Id == feature.RepoId));
        Assert.Equal(own, Assert.Single(h.Launcher.Launches).WorkingDirectory);
    }

    [Fact]
    public async Task RecycleSkipsLockedGroupUntilUnlock()
    {
        using var h = new Harness();
        var feature = h.AddFeature(FeatureStatus.Implementation, AutomationLevel.None);
        feature.Branch = "john/feature/locked";
        h.Context.SaveChanges();
        var repo = h.Context.Repos.Single();
        var path = WorkingCopyAllocator.PathOf(repo);
        h.Git.Branches[path] = "john/feature/locked";
        new FeatureWorkflow(h.Context, h.Clock).ManualMove(feature.Id, FeatureStatus.Complete, false, false, confirmed: true);
        h.Group.IsLocked = true;
        h.Context.SaveChanges();

        await h.Engine().TickAsync();

        Assert.Empty(h.Git.Resets);
        Assert.Equal(RepoCleanupStatus.Pending, h.Context.Repos.Single().CleanupStatus);

        h.Group.IsLocked = false;
        h.Context.SaveChanges();
        await h.Engine().TickAsync();

        Assert.Equal([(path, "main")], h.Git.Resets);
        Assert.Equal(RepoCleanupStatus.None, h.Context.Repos.Single().CleanupStatus);
    }
}



public class WorkingCopyAllocatorTests
{
    [Fact]
    public void PreSaveRecheckRefusesGroupLockedAfterFindGroup()
    {
        var (dir, db) = Create();
        using (dir)
        using (db)
        {
            var group = new RepoGroup { Name = "A", Path = "/a", SortOrder = 1 };
            var (project, workItem, feature) = Seed.Feature(db, FeatureStatus.Discovery);
            db.Repos.Add(new Repo { Project = project, RepoGroup = group, FolderName = "p" });
            db.SaveChanges();
            var git = new FakeGitInspector();
            git.OnIsDirty = _ =>
            {
                using var second = dir.CreateContext();
                second.RepoGroups.Single(g => g.Id == group.Id).IsLocked = true;
                second.SaveChanges();
            };
            var report = new TickReport();

            new WorkingCopyAllocator(db, git).Allocate(report);

            using var fresh = dir.CreateContext();
            Assert.Null(fresh.Features.Single(f => f.Id == feature.Id).RepoId);
            Assert.Contains(feature.Id, report.WaitingForCopy);
            Assert.Contains(report.WaitReasons[workItem.Id], b => b.Reason == CopyBlockReason.GroupLocked);
        }
    }

    private static (TestDirectory Dir, DevCraftDbContext Db) Create()
    {
        var dir = new TestDirectory();
        return (dir, dir.CreateContext());
    }

    [Fact]
    public void Allocate_FirstGroupWithAllReposFree_IsChosen()
    {
        var (dir, db) = Create();
        using (dir)
        using (db)
        {
            var groupA = new RepoGroup { Name = "A", Path = "/a", SortOrder = 1 };
            var groupB = new RepoGroup { Name = "B", Path = "/b", SortOrder = 2 };
            var (project, workItem, feature) = Seed.Feature(db, FeatureStatus.Discovery);
            var other = new Project { Name = "Other", RemoteRepoUrl = "https://example.test/o" };
            db.Projects.Add(other);
            db.WorkItemProjects.Add(new WorkItemProject { WorkItem = workItem, Project = other, Writes = false });
            db.Repos.AddRange(
                new Repo { Project = project, RepoGroup = groupA, FolderName = "p" },
                new Repo { Project = project, RepoGroup = groupB, FolderName = "p" },
                new Repo { Project = other, RepoGroup = groupB, FolderName = "o" });
            db.SaveChanges();

            var report = new TickReport();
            new WorkingCopyAllocator(db, new FakeGitInspector()).Allocate(report);

            var assigned = db.Features.Single(f => f.Id == feature.Id);
            Assert.Equal(groupB.Id, db.Repos.Single(r => r.Id == assigned.RepoId).RepoGroupId);
        }
    }

    [Fact]
    public void Allocate_ForPrsGroup_IsNeverUsed()
    {
        var (dir, db) = Create();
        using (dir)
        using (db)
        {
            var reviews = new RepoGroup { Name = "Reviews", Path = "/r", ForPrs = true };
            var (project, _, feature) = Seed.Feature(db, FeatureStatus.Discovery);
            db.Repos.Add(new Repo { Project = project, RepoGroup = reviews, FolderName = "p" });
            db.SaveChanges();

            var report = new TickReport();
            new WorkingCopyAllocator(db, new FakeGitInspector()).Allocate(report);

            Assert.Null(db.Features.Single().RepoId);
            Assert.Contains(feature.Id, report.WaitingForCopy);
        }
    }

    [Fact]
    public void Allocate_BusyCopy_Waits()
    {
        var (dir, db) = Create();
        using (dir)
        using (db)
        {
            var group = new RepoGroup { Name = "A", Path = "/a" };
            var (project, _, first) = Seed.Feature(db, FeatureStatus.Research);
            var repo = new Repo { Project = project, RepoGroup = group, FolderName = "p" };
            db.Repos.Add(repo);
            db.Features.Single(f => f.Id == first.Id).Repo = repo;
            var workItem2 = new WorkItem { Name = "Second", Number = 99, AutomationLevel = AutomationLevel.Full };
            var second = new Feature { Name = "S", Project = project, WorkItem = workItem2 };
            workItem2.Projects.Add(new WorkItemProject { Project = project, Writes = true });
            db.Features.Add(second);
            db.SaveChanges();

            var report = new TickReport();
            new WorkingCopyAllocator(db, new FakeGitInspector()).Allocate(report);

            Assert.Null(db.Features.Single(f => f.Id == second.Id).RepoId);
            Assert.Contains(second.Id, report.WaitingForCopy);
        }
    }

    [Fact]
    public void Allocate_DirtyCopy_IsSkipped()
    {
        var (dir, db) = Create();
        using (dir)
        using (db)
        {
            var group = new RepoGroup { Name = "A", Path = "/a", SortOrder = 1 };
            var groupB = new RepoGroup { Name = "B", Path = "/b", SortOrder = 2 };
            var (project, _, feature) = Seed.Feature(db, FeatureStatus.Discovery);
            db.Repos.Add(new Repo { Project = project, RepoGroup = group, FolderName = "p" });
            db.Repos.Add(new Repo { Project = project, RepoGroup = groupB, FolderName = "p" });
            db.SaveChanges();
            var git = new FakeGitInspector();
            git.Dirty.Add(Path.Combine("/a", "p"));

            var report = new TickReport();
            new WorkingCopyAllocator(db, git).Allocate(report);

            Assert.Equal(groupB.Id, db.Repos.Single(r => r.Id == db.Features.Single().RepoId).RepoGroupId);
            Assert.Contains(Path.Combine("/a", "p"), report.DirtyCopies);
        }
    }
}

public class IdleFeatureCopyTests
{
    private static (TestDirectory Dir, DevCraftDbContext Db, Feature Feature, RepoGroup Group) Create(AutomationLevel automation)
    {
        var dir = new TestDirectory();
        var db = dir.CreateContext();
        var group = new RepoGroup { Name = "A", Path = "/a", SortOrder = 1 };
        var (project, _, feature) = Seed.Feature(db, FeatureStatus.Implementation, automation);
        db.Repos.Add(new Repo { Project = project, RepoGroup = group, FolderName = "p" });
        db.SaveChanges();
        return (dir, db, feature, group);
    }

    [Fact]
    public void Allocate_SkipsFeatureOnManualWorkItemWithoutRunRequested()
    {
        var (dir, db, feature, _) = Create(AutomationLevel.None);
        using (dir)
        using (db)
        {
            var report = new TickReport();
            new WorkingCopyAllocator(db, new FakeGitInspector()).Allocate(report);

            Assert.Null(db.Features.Single(f => f.Id == feature.Id).RepoId);
            Assert.DoesNotContain(feature.Id, report.WaitingForCopy);
        }
    }

    [Fact]
    public void Allocate_AssignsFeatureWhenRunRequested()
    {
        var (dir, db, feature, _) = Create(AutomationLevel.None);
        using (dir)
        using (db)
        {
            db.Features.Single(f => f.Id == feature.Id).RunRequested = true;
            db.SaveChanges();

            new WorkingCopyAllocator(db, new FakeGitInspector()).Allocate(new TickReport());

            Assert.NotNull(db.Features.Single(f => f.Id == feature.Id).RepoId);
        }
    }

    [Theory]
    [InlineData(AutomationLevel.Full)]
    [InlineData(AutomationLevel.Gated)]
    public void Allocate_AssignsFeatureOnAutomatedWorkItem(AutomationLevel automation)
    {
        var (dir, db, feature, _) = Create(automation);
        using (dir)
        using (db)
        {
            new WorkingCopyAllocator(db, new FakeGitInspector()).Allocate(new TickReport());

            Assert.NotNull(db.Features.Single(f => f.Id == feature.Id).RepoId);
        }
    }
}

public class AgentCommandBuilderTests
{
    [Fact]
    public void Build_Claude_UsesModelEffortAndPromptFile()
    {
        var system = new AgentSystem { Executable = "claude", Arguments = "-p --dangerously-skip-permissions", ModelArg = "--model", ThinkingLevelArg = "--effort" };

        var command = AgentCommandBuilder.Build(system, "opus", "high", "/tmp/p.md", new FakeShellRunner(), windows: false);

        Assert.Equal("claude -p --dangerously-skip-permissions --model 'opus' --effort 'high' < '/tmp/p.md'", command);
    }

    [Fact]
    public void Build_CodexStyleValuePlaceholder_IsSubstituted()
    {
        var system = new AgentSystem { Executable = "codex", Arguments = "exec --dangerously-bypass-approvals-and-sandbox -", ModelArg = "-m", ThinkingLevelArg = "-c model_reasoning_effort={value}" };

        var command = AgentCommandBuilder.Build(system, "gpt-5", null, "/tmp/p.md", new FakeShellRunner(), windows: false);

        Assert.Equal("codex exec --dangerously-bypass-approvals-and-sandbox - -m 'gpt-5' < '/tmp/p.md'", command);
    }

    [Fact]
    public void Build_Windows_PipesPromptFile()
    {
        var system = new AgentSystem { Executable = "claude", Arguments = "-p", ModelArg = "--model", ThinkingLevelArg = "--effort" };

        var command = AgentCommandBuilder.Build(system, "opus", "low", @"C:\d\p.md", new FakeShellRunner(), windows: true);

        Assert.Equal(@"Get-Content -Raw -LiteralPath 'C:\d\p.md' | claude -p --model 'opus' --effort 'low'", command);
    }

    [Fact]
    public void Build_UsesResolvedPathWhenPresent()
    {
        using var directory = new TestDirectory();
        var path = directory.File("claude");
        File.WriteAllText(path, "");
        var system = new AgentSystem { Executable = "claude", ResolvedPath = path, Arguments = "-p", ModelArg = "--model" };

        var command = AgentCommandBuilder.Build(system, "opus", null, "/tmp/p.md", new FakeShellRunner(), windows: false);

        Assert.Equal($"'{path}' -p --model 'opus' < '/tmp/p.md'", command);
    }

    [Fact]
    public void Build_ResolvedPathGone_UsesExecutable()
    {
        var system = new AgentSystem { Executable = "claude", ResolvedPath = "/nonexistent/claude", Arguments = "-p" };

        var command = AgentCommandBuilder.Build(system, null, null, "/tmp/p.md", new FakeShellRunner(), windows: false);

        Assert.Equal("claude -p < '/tmp/p.md'", command);
    }

    [Fact]
    public void Build_WindowsResolvedPath_UsesCallOperator()
    {
        using var directory = new TestDirectory();
        var path = directory.File("claude.exe");
        File.WriteAllText(path, "");
        var system = new AgentSystem { Executable = "claude", ResolvedPath = path, Arguments = "-p" };

        var command = AgentCommandBuilder.Build(system, null, null, @"C:\d\p.md", new FakeShellRunner(), windows: true);

        Assert.Equal($"Get-Content -Raw -LiteralPath 'C:\\d\\p.md' | & '{path}' -p", command);
    }
}

public class PullRequestServiceTests
{
    [Fact]
    public async Task Create_Success_ReturnsUrl()
    {
        var shell = new FakeShellRunner();
        shell.Enqueue(0, "Creating pull request...\nhttps://github.com/o/r/pull/3\n");

        var result = await new PullRequestService(shell).CreateAsync("/w", "main", "b", "T", "/f.md");

        Assert.True(result.Ok);
        Assert.Equal("https://github.com/o/r/pull/3", result.Url);
        Assert.Equal("gh pr create --title 'T' --body-file '/f.md' --base 'main' --head 'b'", shell.Calls.Single().Command);
    }

    [Fact]
    public async Task Create_GhFails_ReturnsError()
    {
        var shell = new FakeShellRunner();
        shell.Enqueue(4, "", "To get started with GitHub CLI, please run: gh auth login");

        var result = await new PullRequestService(shell).CreateAsync("/w", null, null, "T", "/f.md");

        Assert.False(result.Ok);
        Assert.Contains("gh auth login", result.Error);
        Assert.Equal("gh pr create --title 'T' --body-file '/f.md'", shell.Calls.Single().Command);
    }

    [Fact]
    public async Task IsMerged_ReadsState()
    {
        var shell = new FakeShellRunner();
        shell.Enqueue(0, "MERGED\n");

        Assert.True(await new PullRequestService(shell).IsMergedAsync("/w", "https://github.com/o/r/pull/3"));
    }
}
