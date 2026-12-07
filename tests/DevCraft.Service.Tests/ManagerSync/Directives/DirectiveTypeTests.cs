using DevCraft.Core.Domain;
using DevCraft.Core.Domain.ManagerSync;
using DevCraft.Core.ManagerSync.Api;
using DevCraft.Core.ManagerSync.Directives;
using DevCraft.Core.Workflow;

namespace DevCraft.Service.Tests.ManagerSync.Directives;

/// <summary>
/// One case per directive type, for success and for each deliberate rejection, run through the executor and the shared
/// operations (WI-128 TEST-122 to TEST-131; R27 to R29b, R33, R33a).
/// </summary>
[Collection("Service")]
public class DirectiveTypeTests(DirectiveServiceFactory factory) : IClassFixture<DirectiveServiceFactory>
{
    private const string MergedPr = "https://github.com/o/r/pull/";

    private readonly DirectiveHarness _h = new(factory);

    /// <summary>Runs one directive and returns its final event; asserts InProgress came first and exactly one final was sent.</summary>
    private async Task<ManagerSyncDirectiveEvent> Run(ManagerSyncDirective directive)
    {
        await _h.RunAsync(directive);
        var events = _h.Api.EventsFor(directive.Id).ToList();
        Assert.Equal(2, events.Count);
        Assert.Equal(ManagerSyncDirectiveStatus.InProgress, events[0].NewStatus);
        Assert.Equal(ManagerDirectiveState.Reported, _h.Journal(directive.Id)!.State);
        return events[1];
    }

    private string PullRequest(string state)
    {
        var url = MergedPr + Random.Shared.Next(1, 1_000_000);
        factory.Shell.PullRequests[url] = state;
        return url;
    }

    // TEST-122
    [Fact]
    public async Task MarkWorkItemReady_UnapprovedWithProject_BecomesReady()
    {
        var id = _h.SeedWorkItem(WorkItemStatus.Unapproved);

        var final = await Run(FakeDirectives.WorkItem(ManagerDirectiveTypes.MarkWorkItemReady, id));

        Assert.Equal(ManagerSyncDirectiveStatus.Completed, final.NewStatus);
        Assert.Equal(WorkItemStatus.Ready, _h.WorkItemOf(id).Status);
    }

    [Fact]
    public async Task MarkWorkItemReady_WithoutProject_RejectedWithRuleText()
    {
        var id = _h.SeedWorkItem(WorkItemStatus.Unapproved, withProject: false);

        var final = await Run(FakeDirectives.WorkItem(ManagerDirectiveTypes.MarkWorkItemReady, id));

        Assert.Equal((ManagerSyncDirectiveStatus.Rejected, WorkItemWorkflow.NoProjects), (final.NewStatus, final.Message));
        Assert.Equal(WorkItemStatus.Unapproved, _h.WorkItemOf(id).Status);
    }

    // TEST-123
    [Fact]
    public async Task RerunWorkItemInit_ReadyWithPlan_Reruns()
    {
        var id = _h.SeedWorkItem(WorkItemStatus.Ready, initPlan: "{\"plan\":1}");

        var final = await Run(FakeDirectives.WorkItem(ManagerDirectiveTypes.RerunWorkItemInit, id));

        Assert.Equal(ManagerSyncDirectiveStatus.Completed, final.NewStatus);
        Assert.Null(_h.WorkItemOf(id).InitPlan);
    }

    [Fact]
    public async Task RerunWorkItemInit_WithoutPlan_Rejected()
    {
        var id = _h.SeedWorkItem(WorkItemStatus.Ready);

        var final = await Run(FakeDirectives.WorkItem(ManagerDirectiveTypes.RerunWorkItemInit, id));

        Assert.Equal(ManagerSyncDirectiveStatus.Rejected, final.NewStatus);
        Assert.Equal("Init can be rerun only while the Work Item waits for a Repo Group.", final.Message);
    }

    // TEST-124
    [Fact]
    public async Task RunFeature_OpenIdle_RunRequested()
    {
        var id = _h.SeedFeature(FeatureStatus.Planning);

        var final = await Run(FakeDirectives.Feature(ManagerDirectiveTypes.RunFeature, id));

        Assert.Equal(ManagerSyncDirectiveStatus.Completed, final.NewStatus);
        Assert.True(_h.FeatureOf(id).RunRequested);
    }

    [Theory]
    [InlineData(FeatureStatus.Planning, true)]
    [InlineData(FeatureStatus.Approval, false)]
    public async Task RunFeature_ActiveOrApproval_Rejected(FeatureStatus status, bool active)
    {
        var id = _h.SeedFeature(status, active: active);

        var final = await Run(FakeDirectives.Feature(ManagerDirectiveTypes.RunFeature, id));

        Assert.Equal((ManagerSyncDirectiveStatus.Rejected, "This Feature is not waiting for the operator."), (final.NewStatus, final.Message));
        Assert.False(_h.FeatureOf(id).RunRequested);
    }

    // TEST-125
    [Fact]
    public async Task MoveFeature_ImplementationToApproval_PlainMove_Completed()
    {
        var id = _h.SeedFeature(FeatureStatus.Implementation, PullRequest("OPEN"));

        var final = await Run(FakeDirectives.Feature(ManagerDirectiveTypes.MoveFeature, id, targetStatus: "Approval"));

        Assert.Equal(ManagerSyncDirectiveStatus.Completed, final.NewStatus);
        Assert.Equal(FeatureStatus.Approval, _h.FeatureOf(id).Status);
        var log = _h.LogsOf(id).Last();
        Assert.Equal(("Moved from Implementation to Approval by Manager (remote).", LogAuthor.ManagerOrigin), (log.Content, log.Origin));
    }

    /// <summary>The normal first pass: no pull request exists yet, and the warning says no work is lost (R29a, R29b).</summary>
    [Fact]
    public async Task MoveFeature_ImplementationToApproval_NoPullRequest_Completed()
    {
        var id = _h.SeedFeature(FeatureStatus.Implementation);

        var final = await Run(FakeDirectives.Feature(ManagerDirectiveTypes.MoveFeature, id, targetStatus: "Approval"));

        Assert.Equal(ManagerSyncDirectiveStatus.Completed, final.NewStatus);
        Assert.Equal(FeatureStatus.Approval, _h.FeatureOf(id).Status);
    }

    /// <summary>A missing pull request still blocks a remote Complete (R29b).</summary>
    [Fact]
    public async Task MoveFeature_ToCompleteWithoutPullRequest_Rejected()
    {
        var id = _h.SeedFeature(FeatureStatus.Implementation);

        var final = await Run(FakeDirectives.Feature(ManagerDirectiveTypes.MoveFeature, id, targetStatus: "Complete"));

        Assert.Equal(ManagerSyncDirectiveStatus.Rejected, final.NewStatus);
        Assert.Contains("No pull request exists", final.Message);
        Assert.Equal(FeatureStatus.Implementation, _h.FeatureOf(id).Status);
    }

    [Fact]
    public async Task MoveFeature_ImplementationToComplete_MergedNoRun_CompletedDespiteSkipsApproval()
    {
        var id = _h.SeedFeature(FeatureStatus.Implementation, PullRequest("MERGED"));

        var final = await Run(FakeDirectives.Feature(ManagerDirectiveTypes.MoveFeature, id, targetStatus: "Complete"));

        Assert.Equal(ManagerSyncDirectiveStatus.Completed, final.NewStatus);
        Assert.Equal(FeatureStatus.Complete, _h.FeatureOf(id).Status);
    }

    [Theory]
    [InlineData(FeatureStatus.Implementation, "Review")]
    [InlineData(FeatureStatus.Implementation, "Implementation")]
    [InlineData(FeatureStatus.Implementation, null)]
    public async Task MoveFeature_OtherTarget_RejectedNamingAllowedTransitions(FeatureStatus status, string? target)
    {
        var id = _h.SeedFeature(status, PullRequest("MERGED"));

        var final = await Run(FakeDirectives.Feature(ManagerDirectiveTypes.MoveFeature, id, targetStatus: target));

        Assert.Equal(ManagerSyncDirectiveStatus.Rejected, final.NewStatus);
        Assert.Contains("Implementation to Approval or from Implementation to Complete", final.Message);
        Assert.Equal(status, _h.FeatureOf(id).Status);
    }

    [Fact]
    public async Task MoveFeature_FromResearch_RejectedNamingAllowedTransitions()
    {
        var id = _h.SeedFeature(FeatureStatus.Research, PullRequest("MERGED"));

        var final = await Run(FakeDirectives.Feature(ManagerDirectiveTypes.MoveFeature, id, targetStatus: "Approval"));

        Assert.Equal(ManagerSyncDirectiveStatus.Rejected, final.NewStatus);
        Assert.Contains("Only an Implementation Feature can be moved to Approval or Complete", final.Message);
        Assert.Equal(FeatureStatus.Research, _h.FeatureOf(id).Status);
    }

    [Fact]
    public async Task MoveFeature_RunningAgent_RejectedWithWarningAndRunKept()
    {
        var id = _h.SeedFeature(FeatureStatus.Implementation, PullRequest("OPEN"), openRun: true, active: true);

        var final = await Run(FakeDirectives.Feature(ManagerDirectiveTypes.MoveFeature, id, targetStatus: "Approval"));

        Assert.Equal(ManagerSyncDirectiveStatus.Rejected, final.NewStatus);
        Assert.Contains("An agent is running or a run is requested; it will be stopped.", final.Message);
        Assert.Equal(FeatureStatus.Implementation, _h.FeatureOf(id).Status);
        Assert.Null(_h.Read(db => db.AgentRuns.Single(r => r.FeatureId == id).EndedAt));
    }

    [Theory]
    [InlineData("OPEN")]
    [InlineData(DirectiveShell.Unavailable)]
    public async Task MoveFeature_ToCompleteWithUnmergedPr_Rejected(string prState)
    {
        var id = _h.SeedFeature(FeatureStatus.Implementation, PullRequest(prState));

        var final = await Run(FakeDirectives.Feature(ManagerDirectiveTypes.MoveFeature, id, targetStatus: "Complete"));

        Assert.Equal(ManagerSyncDirectiveStatus.Rejected, final.NewStatus);
        Assert.Contains(FeatureWorkflow.PullRequestNotMerged, final.Message);
        Assert.Equal(FeatureStatus.Implementation, _h.FeatureOf(id).Status);
    }

    // TEST-126
    [Fact]
    public async Task UnblockFeature_Blocked_UnblockedWithRemoteComment()
    {
        var id = _h.SeedFeature(FeatureStatus.Planning);
        _h.Read(db => new FeatureWorkflow(db, Core.SystemClock.Instance).Block(id, LogAuthor.Operator, "need input"));

        var final = await Run(FakeDirectives.Feature(ManagerDirectiveTypes.UnblockFeature, id, "answered on Manager"));

        Assert.Equal(ManagerSyncDirectiveStatus.Completed, final.NewStatus);
        Assert.Equal(FeatureStatus.Planning, _h.FeatureOf(id).Status);
        var log = _h.LogsOf(id).Last();
        Assert.Equal(("answered on Manager", LogAuthor.ManagerOrigin), (log.Content, log.Origin));
    }

    /// <summary>WI-133 TASK-012: the Manager directive goes through the same Unblock, so it stops a running resolver too.</summary>
    [Fact]
    public async Task UnblockFeature_StopsRunningResolver()
    {
        var id = _h.SeedFeature(FeatureStatus.Planning);
        var resolverId = _h.Read(db =>
        {
            new FeatureWorkflow(db, Core.SystemClock.Instance).Block(id, LogAuthor.Operator, "need input");
            var resolver = new AgentRun { Kind = AgentRunKind.Blocked, FeatureId = id, Status = FeatureStatus.Blocked };
            db.Features.Single(f => f.Id == id).IsActive = true;
            db.AgentRuns.Add(resolver);
            db.SaveChanges();
            return resolver.Id;
        });

        var final = await Run(FakeDirectives.Feature(ManagerDirectiveTypes.UnblockFeature, id, "answered on Manager"));

        Assert.Equal(ManagerSyncDirectiveStatus.Completed, final.NewStatus);
        Assert.Equal(AgentRunOutcome.Canceled, _h.Read(db => db.AgentRuns.Single(r => r.Id == resolverId).Outcome));
        Assert.Equal(FeatureStatus.Planning, _h.FeatureOf(id).Status);
    }

    private Guid BlockedAtLimit()
    {
        var id = _h.SeedFeature(FeatureStatus.Planning);
        _h.Read(db =>
        {
            new FeatureWorkflow(db, Core.SystemClock.Instance).Block(id, LogAuthor.Operator, "need input");
            var feature = db.Features.Single(f => f.Id == id);
            feature.ResolutionAttempts = 2;
            var system = new AgentSystem { Name = "Sys" + Guid.NewGuid().ToString("N")[..6], Executable = "claude" };
            var model = new AgentSystemModel { Name = "opus", Value = "opus", AgentSystem = system };
            db.Agents.Add(new Agent { Name = "Blocked " + system.Name, System = system, Model = model, Status = FeatureStatus.Blocked, ProjectId = feature.ProjectId });
            return db.SaveChanges();
        });
        return id;
    }

    /// <summary>WI-133 C7: Manager Run and Unblock directives are operator actions, so they reset the attempt count.</summary>
    [Theory]
    [InlineData(ManagerDirectiveTypes.RunFeature)]
    [InlineData(ManagerDirectiveTypes.UnblockFeature)]
    public async Task RunFeature_And_UnblockFeature_ResetCount(string type)
    {
        var id = BlockedAtLimit();

        var final = await Run(FakeDirectives.Feature(type, id, "go on"));

        Assert.Equal(ManagerSyncDirectiveStatus.Completed, final.NewStatus);
        Assert.Null(_h.FeatureOf(id).ResolutionAttempts);
    }

    /// <summary>WI-133 C7: Manager comment text never grants approval and never resets the count.</summary>
    [Fact]
    public async Task AddFeatureComment_DoesNotResetCount()
    {
        var id = BlockedAtLimit();

        var final = await Run(FakeDirectives.Feature(ManagerDirectiveTypes.AddFeatureComment, id, "approved, go ahead"));

        Assert.Equal(ManagerSyncDirectiveStatus.Completed, final.NewStatus);
        Assert.Equal((2, FeatureStatus.Blocked), (_h.FeatureOf(id).ResolutionAttempts, _h.FeatureOf(id).Status));
    }

    [Fact]
    public async Task UnblockFeature_NotBlocked_Rejected()
    {
        var id = _h.SeedFeature(FeatureStatus.Planning);

        var final = await Run(FakeDirectives.Feature(ManagerDirectiveTypes.UnblockFeature, id, "nothing to unblock"));

        Assert.Equal((ManagerSyncDirectiveStatus.Rejected, "Only a blocked Feature can be unblocked."), (final.NewStatus, final.Message));
        Assert.Empty(_h.LogsOf(id));
    }

    // TEST-127
    [Theory]
    [InlineData(null)]
    [InlineData("Implementation")]
    public async Task ReturnFeature_ApprovalWithText_ReturnedToImplementation(string? target)
    {
        var id = _h.SeedFeature(FeatureStatus.Approval);

        var final = await Run(FakeDirectives.Feature(ManagerDirectiveTypes.ReturnFeature, id, "rename the method", targetStatus: target));

        Assert.Equal(ManagerSyncDirectiveStatus.Completed, final.NewStatus);
        Assert.Equal(FeatureStatus.Implementation, _h.FeatureOf(id).Status);
        var log = _h.LogsOf(id).Last();
        Assert.Equal(("rename the method", LogAuthor.ManagerOrigin), (log.Content, log.Origin));
    }

    [Theory]
    [InlineData("   ", null, "ReturnFeature needs instructions")]
    [InlineData("fix it", "Planning", "ReturnFeature only returns a Feature from Approval to Implementation.")]
    public async Task ReturnFeature_EmptyTextOrOtherTarget_Rejected(string text, string? target, string reason)
    {
        var id = _h.SeedFeature(FeatureStatus.Approval);

        var final = await Run(FakeDirectives.Feature(ManagerDirectiveTypes.ReturnFeature, id, text, targetStatus: target));

        Assert.Equal(ManagerSyncDirectiveStatus.Rejected, final.NewStatus);
        Assert.Contains(reason, final.Message);
        Assert.Equal(FeatureStatus.Approval, _h.FeatureOf(id).Status);
    }

    // TEST-128
    [Fact]
    public async Task CompleteFeature_MergedPr_Completed()
    {
        var id = _h.SeedFeature(FeatureStatus.Approval, PullRequest("MERGED"));

        var final = await Run(FakeDirectives.Feature(ManagerDirectiveTypes.CompleteFeature, id));

        Assert.Equal(ManagerSyncDirectiveStatus.Completed, final.NewStatus);
        Assert.Equal(FeatureStatus.Complete, _h.FeatureOf(id).Status);
    }

    [Theory]
    [InlineData("OPEN")]
    [InlineData(DirectiveShell.Unavailable)]
    [InlineData(null)]
    public async Task CompleteFeature_UnmergedMissingOrGhUnavailable_RejectedWithWarning(string? prState)
    {
        var id = _h.SeedFeature(FeatureStatus.Approval, prState is null ? null : PullRequest(prState));
        var commandsBefore = factory.Shell.Commands.Count;

        var final = await Run(FakeDirectives.Feature(ManagerDirectiveTypes.CompleteFeature, id));

        Assert.Equal((ManagerSyncDirectiveStatus.Rejected, "The pull request is not merged. Complete anyway?"), (final.NewStatus, final.Message));
        Assert.Equal(FeatureStatus.Approval, _h.FeatureOf(id).Status);
        if (prState is not null)
        {
            // The merge check really ran: the directive path never passes confirmed = true (which skips it).
            Assert.Contains(factory.Shell.Commands.Skip(commandsBefore), c => c.StartsWith("gh pr view", StringComparison.Ordinal));
        }
    }

    // TEST-129
    [Fact]
    public async Task AddFeatureComment_LoggedAsRemote()
    {
        var id = _h.SeedFeature(FeatureStatus.Implementation);

        var final = await Run(FakeDirectives.Feature(ManagerDirectiveTypes.AddFeatureComment, id, "from the web"));

        Assert.Equal(ManagerSyncDirectiveStatus.Completed, final.NewStatus);
        var log = Assert.Single(_h.LogsOf(id));
        Assert.Equal((LogType.Comment, "from the web", LogAuthor.ManagerOrigin), (log.Type, log.Content, log.Origin));
    }

    [Fact]
    public async Task AddFeatureComment_Empty_Rejected()
    {
        var id = _h.SeedFeature(FeatureStatus.Implementation);

        var final = await Run(FakeDirectives.Feature(ManagerDirectiveTypes.AddFeatureComment, id, ""));

        Assert.Equal((ManagerSyncDirectiveStatus.Rejected, "AddFeatureComment needs instructions; none were given."), (final.NewStatus, final.Message));
        Assert.Empty(_h.LogsOf(id));
    }

    // TEST-130
    [Fact]
    public async Task ProvideInstructions_Feature_RemoteMarkedComment()
    {
        var id = _h.SeedFeature(FeatureStatus.Analysis);

        var final = await Run(FakeDirectives.Feature(ManagerDirectiveTypes.ProvideInstructions, id, "use the blue theme"));

        Assert.Equal(ManagerSyncDirectiveStatus.Completed, final.NewStatus);
        var log = Assert.Single(_h.LogsOf(id));
        Assert.Equal((LogType.Comment, "use the blue theme", LogAuthor.ManagerOrigin), (log.Type, log.Content, log.Origin));
    }

    [Fact]
    public async Task ProvideInstructions_WorkItem_RejectedWithExactTextAndNothingChanges()
    {
        var id = _h.SeedWorkItem(WorkItemStatus.Ready);
        var before = _h.Read(db => System.Text.Json.JsonSerializer.Serialize(db.WorkItems.Single(w => w.Id == id)));

        var final = await Run(FakeDirectives.WorkItem(ManagerDirectiveTypes.ProvideInstructions, id, "do it this way"));

        Assert.Equal(ManagerSyncDirectiveStatus.Rejected, final.NewStatus);
        Assert.Equal("Work Items do not accept instructions; use DismissWorkItemError or RerunWorkItemInit", final.Message);
        Assert.Equal(before, _h.Read(db => System.Text.Json.JsonSerializer.Serialize(db.WorkItems.Single(w => w.Id == id))));
    }

    // TEST-131
    [Fact]
    public async Task DismissWorkItemError_ErrorOlderThanDirective_Dismissed()
    {
        var created = DateTimeOffset.UtcNow.AddMinutes(-1);
        var id = _h.SeedWorkItem(WorkItemStatus.Ready, error: "init failed", errorAt: created.UtcDateTime.AddMinutes(-5));

        var final = await Run(FakeDirectives.WorkItem(ManagerDirectiveTypes.DismissWorkItemError, id, createdAt: created));

        Assert.Equal(ManagerSyncDirectiveStatus.Completed, final.NewStatus);
        Assert.True(_h.WorkItemOf(id).LastErrorDismissed);
    }

    [Theory]
    [InlineData(30)]
    [InlineData(4)]
    [InlineData(-4)]
    public async Task DismissWorkItemError_ErrorNewerOrWithinFiveSeconds_Rejected(int errorSecondsAfterDirective)
    {
        var created = DateTimeOffset.UtcNow.AddMinutes(-2);
        var id = _h.SeedWorkItem(WorkItemStatus.Ready, error: "init failed", errorAt: created.UtcDateTime.AddSeconds(errorSecondsAfterDirective));

        var final = await Run(FakeDirectives.WorkItem(ManagerDirectiveTypes.DismissWorkItemError, id, createdAt: created));

        Assert.Equal((ManagerSyncDirectiveStatus.Rejected, ManagerDirectiveMessages.ErrorNewerThanDirective), (final.NewStatus, final.Message));
        Assert.False(_h.WorkItemOf(id).LastErrorDismissed);
    }

    [Fact]
    public async Task DismissWorkItemError_NoError_Rejected()
    {
        var id = _h.SeedWorkItem(WorkItemStatus.Ready);

        var final = await Run(FakeDirectives.WorkItem(ManagerDirectiveTypes.DismissWorkItemError, id));

        Assert.Equal((ManagerSyncDirectiveStatus.Rejected, ManagerDirectiveMessages.NoErrorToDismiss), (final.NewStatus, final.Message));
    }
}
