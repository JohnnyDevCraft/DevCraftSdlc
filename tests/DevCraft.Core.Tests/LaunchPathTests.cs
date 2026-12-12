using DevCraft.Core.Automation;
using DevCraft.Core.Domain;
using DevCraft.Core.Workflow;

namespace DevCraft.Core.Tests;

/// <summary>
/// One interactive launch path for every tracked run (Spec R1, R7): every run kind opens a terminal at every automation
/// level, the old launch decision survives only as the attended flag, and a launch that cannot open a terminal fails
/// with no headless retry.
/// </summary>
public class LaunchPathTests
{
    public enum RunCase
    {
        StepNone,
        StepGatedRun,
        StepFull,
        Blocked,
        WorkInitLoop,
        WorkInitInteractive,
        Import,
        ImportFromUrl,
        Review,
        Summary,
        RetryAfterFailure,
        OperatorRunOnFull,
    }

    public static TheoryData<RunCase, bool> Cases() => new()
    {
        { RunCase.StepNone, true },
        { RunCase.StepGatedRun, true },
        { RunCase.StepFull, false },
        { RunCase.Blocked, false },
        { RunCase.WorkInitLoop, false },
        { RunCase.WorkInitInteractive, true },
        { RunCase.Import, false },
        { RunCase.ImportFromUrl, false },
        { RunCase.Review, false },
        { RunCase.Summary, false },
        { RunCase.RetryAfterFailure, false },
        { RunCase.OperatorRunOnFull, false },
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task EveryRunKind_LaunchesInteractive_AtEveryLevel(RunCase runCase, bool attended)
    {
        using var h = new EngineHarness();

        var run = await StartAsync(h, runCase);

        Assert.True(run.Interactive);
        Assert.Equal(attended, run.Attended);
        Assert.NotNull(run.ProcessStartedAt);
        Assert.Contains(h.Launcher.Launches, l => l.RunId == run.Id);
    }

    [Fact]
    public async Task Level_StillGatesWhenRunsStart()
    {
        using var h = new EngineHarness();
        h.AddAgent(FeatureStatus.Research, gated: true);
        h.AddFeature(FeatureStatus.Research, AutomationLevel.Gated);

        await h.Engine().TickAsync();
        Assert.Empty(h.Launcher.Launches);

        h.Context.Features.Single().RunRequested = true;
        h.Context.SaveChanges();
        await h.Engine().TickAsync();

        Assert.Single(h.Launcher.Launches);
    }

    [Fact]
    public async Task TerminalFallback_IsNotedOnTheFeature_AndTheRunStillStarts()
    {
        using var h = new EngineHarness();
        h.Launcher.TerminalId = "gnome-terminal";
        h.Launcher.FellBackFrom = "kitty";
        h.AddAgent(FeatureStatus.Research);
        var feature = h.AddFeature(FeatureStatus.Research, AutomationLevel.Full);

        await h.Engine().TickAsync();

        Assert.Null(h.Context.AgentRuns.Single().EndedAt);
        var note = Assert.Single(h.Context.FeatureLogs.Where(l => l.FeatureId == feature.Id && l.Type == LogType.Comment).ToList());
        Assert.Equal(RunMessages.TerminalFellBack("kitty", "gnome-terminal"), note.Content);
        Assert.NotEqual(FeatureStatus.Blocked, h.Context.Features.Single().Status);
    }

    [Fact]
    public async Task LaunchFailure_NoDesktop_FailsAndBlocks_NoHeadlessRetry()
    {
        using var h = new EngineHarness();
        var attempts = 0;
        const string reason = "The interactive terminal could not be opened: No graphical session is available to the DevCraft service.";
        h.Launcher.Fail = _ =>
        {
            attempts++;
            return new InvalidOperationException(reason);
        };
        h.AddAgent(FeatureStatus.Research);
        h.AddAgent(FeatureStatus.Blocked);
        h.AddFeature(FeatureStatus.Research, AutomationLevel.Full);

        await h.Engine().TickAsync();
        var failed = Assert.Single(h.Context.AgentRuns.ToList());
        Assert.Equal(AgentRunOutcome.Failed, failed.Outcome);
        Assert.Equal(AgentRunEndReason.LaunchFailed, failed.EndReason);
        var feature = h.Context.Features.Single();
        Assert.Equal(FeatureStatus.Blocked, feature.Status);
        Assert.Contains(h.Context.FeatureLogs.ToList(), l => l.Type == LogType.Block && l.Content!.Contains(reason));

        // The Blocked run the block allows fails the same way and is not relaunched either (R7.3).
        await h.Engine().TickAsync();
        await h.Engine().TickAsync();
        await h.Engine().TickAsync();

        Assert.Equal(2, attempts);
        Assert.Empty(h.Launcher.Launches);
        Assert.All(h.Context.AgentRuns.ToList(), r => Assert.Equal(AgentRunOutcome.Failed, r.Outcome));
    }

    [Fact]
    public async Task LaunchFailure_WorkInit_SetsTheWorkItemError()
    {
        using var h = new EngineHarness();
        const string reason = "The interactive terminal could not be opened: no terminal found.";
        h.Launcher.Fail = _ => new InvalidOperationException(reason);
        var item = ReadyItem(h);

        await h.Engine().TickAsync();

        var loaded = h.Context.WorkItems.Single(w => w.Id == item.Id);
        Assert.Contains(reason, loaded.LastError);
        Assert.Equal(AgentRunOutcome.Failed, h.Context.AgentRuns.Single().Outcome);
    }

    private static WorkItem ReadyItem(EngineHarness h, bool ready = true)
    {
        h.Options.BuiltInAgents = new BuiltInAgentChoice("Claude Code", "opus", null);
        h.System.Active = true;
        var item = new WorkItemWorkflow(h.Context, h.Clock).Create(new WorkItem
        {
            Name = "New",
            System = WorkItemSystem.ADO,
            ExternalId = "42",
            ExternalUrl = "https://dev.azure.com/o/p/_workitems/edit/42",
            AutomationLevel = AutomationLevel.Full,
        });
        var project = new Project { Name = "Api", RemoteRepoUrl = "https://example.test/api" };
        h.Context.Projects.Add(project);
        h.Context.SaveChanges();
        new WorkItemProjectWorkflow(h.Context, h.Clock).Add(item.Id, project.Id, writes: true);
        if (ready)
        {
            Assert.True(new WorkItemWorkflow(h.Context, h.Clock).MarkReady(item.Id).Ok);
        }

        return item;
    }

    private static async Task<AgentRun> StartAsync(EngineHarness h, RunCase runCase)
    {
        switch (runCase)
        {
            case RunCase.StepNone:
            case RunCase.StepGatedRun:
            case RunCase.OperatorRunOnFull:
            {
                var level = runCase switch
                {
                    RunCase.StepNone => AutomationLevel.None,
                    RunCase.StepGatedRun => AutomationLevel.Gated,
                    _ => AutomationLevel.Full,
                };
                h.AddAgent(FeatureStatus.Research, gated: runCase == RunCase.StepGatedRun);
                h.AddFeature(FeatureStatus.Research, level);
                h.Context.Features.Single().RunRequested = true;
                h.Context.SaveChanges();
                await h.Engine().TickAsync();
                break;
            }
            case RunCase.StepFull:
                h.AddAgent(FeatureStatus.Research);
                h.AddFeature(FeatureStatus.Research, AutomationLevel.Full);
                await h.Engine().TickAsync();
                break;
            case RunCase.Blocked:
            {
                h.AddAgent(FeatureStatus.Blocked);
                var feature = h.AddFeature(FeatureStatus.Research, AutomationLevel.Full);
                new FeatureWorkflow(h.Context, h.Clock).Block(feature.Id, LogAuthor.Operator, "stuck");
                await h.Engine().TickAsync();
                break;
            }
            case RunCase.WorkInitLoop:
                ReadyItem(h);
                await h.Engine().TickAsync();
                break;
            case RunCase.WorkInitInteractive:
            {
                var item = ReadyItem(h, ready: false);
                Assert.True(h.Engine().StartWorkInitInteractive(item.Id).Ok);
                break;
            }
            case RunCase.Import:
            {
                var item = ReadyItem(h, ready: false);
                Assert.True(h.Engine().StartImport(item.Id, "42").Ok);
                break;
            }
            case RunCase.ImportFromUrl:
            {
                h.System.Active = true;
                h.Context.AgentSystemModels.Add(h.Model);
                h.Context.SaveChanges();
                var result = h.Engine().StartImportFromUrl(WorkItemSystem.Trello, "https://trello.com/c/AbCd1234/7-login", h.System.Id, h.Model.Id, null);
                Assert.True(result.Ok, result.Error);
                break;
            }
            case RunCase.Review:
                h.AddFeature(FeatureStatus.Approval, AutomationLevel.None);
                h.Context.Features.Single().PullRequestUrl = "https://github.com/o/r/pull/1";
                h.Context.ReviewAgents.Add(new ReviewAgent { Name = "Security", System = h.System, Model = h.Model, Active = true });
                h.Context.SaveChanges();
                await h.PollAsync(h.Context.Features.Single());
                await h.Engine().TickAsync();
                break;
            case RunCase.Summary:
                h.Options.BuiltInAgents = new BuiltInAgentChoice("Claude Code", "opus", null);
                h.System.Active = true;
                h.Context.SALogEntries.Add(new SALogEntry { Contents = "Met the platform team", LogDate = h.Clock.UtcNow });
                h.Context.SaveChanges();
                Assert.Equal(SummaryStartStatus.Started, h.Engine().StartSummary(SummaryType.Weekly, Configuration.SituationSettings.Weeks, null).Status);
                break;
            case RunCase.RetryAfterFailure:
            {
                // The first run exits without reporting and blocks the Feature; the Blocked agent's run is the retry.
                h.AddAgent(FeatureStatus.Research);
                h.AddAgent(FeatureStatus.Blocked);
                h.AddFeature(FeatureStatus.Research, AutomationLevel.Full);
                await h.Engine().TickAsync();
                h.Launcher.ExitAll();
                await h.Engine().TickAsync();
                await h.Engine().TickAsync();
                return h.Context.AgentRuns.OrderBy(r => r.StartedAt).ThenBy(r => r.Kind).ToList()
                    .Single(r => r.Kind == AgentRunKind.Blocked);
            }
        }

        return h.Context.AgentRuns.ToList().OrderByDescending(r => r.StartedAt).First();
    }
}
