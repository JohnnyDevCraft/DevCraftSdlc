using DevCraft.Core.Automation;
using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using DevCraft.Core.Workflow;

namespace DevCraft.Core.Tests;

/// <summary>Manual Implementation → Approval / Complete moves and the late-report guard (Spec F, Req 23-26; D14, D18).</summary>
public class ManualMoveTests : IDisposable
{
    private readonly TestDirectory _dir = new();
    private readonly DevCraftDbContext _db;
    private readonly FakeClock _clock = new();

    public ManualMoveTests() => _db = _dir.CreateContext();

    public void Dispose()
    {
        _db.Dispose();
        _dir.Dispose();
    }

    private FeatureWorkflow Workflow => new(_db, _clock);

    private Feature Implementation(string? pullRequestUrl = null, bool withRepo = false)
    {
        var (project, _, feature) = Seed.Feature(_db, FeatureStatus.Implementation, AutomationLevel.None);
        feature.Name = "CLI Logo";
        feature.PullRequestUrl = pullRequestUrl;
        if (withRepo)
        {
            var repo = new Repo { ProjectId = project.Id, RepoGroup = new RepoGroup { Name = "A", Path = "/a" }, FolderName = "p" };
            _db.Repos.Add(repo);
            _db.SaveChanges();
            feature.RepoId = repo.Id;
        }

        _db.SaveChanges();
        return feature;
    }

    [Fact]
    public void ManualMove_ToApproval_Unconfirmed_NeedsConfirmation()
    {
        var feature = Implementation();

        var result = Workflow.ManualMove(feature.Id, FeatureStatus.Approval, false, false, confirmed: false);

        Assert.Contains("Move CLI Logo from Implementation to Approval?", result.Warning);
        Assert.Equal(FeatureStatus.Implementation, _db.Features.Single().Status);
    }

    [Fact]
    public void ManualMove_Unconfirmed_NoReasons_StillNeedsConfirmation()
    {
        var feature = Implementation("https://github.com/o/r/pull/1");
        var logsBefore = _db.FeatureLogs.Count();

        var result = Workflow.ManualMove(feature.Id, FeatureStatus.Approval, false, false, confirmed: false);

        Assert.False(result.Ok);
        Assert.NotNull(result.Warning);
        Assert.Equal(FeatureStatus.Implementation, _db.Features.Single().Status);
        Assert.Equal(logsBefore, _db.FeatureLogs.Count());
    }

    [Fact]
    public void ManualMove_ToApproval_Confirmed_MovesWithoutPullRequest()
    {
        var feature = Implementation();
        _clock.Advance(TimeSpan.FromHours(1));

        var result = Workflow.ManualMove(feature.Id, FeatureStatus.Approval, false, false, confirmed: true);

        Assert.True(result.Ok, result.Error);
        var loaded = _db.Features.Single();
        Assert.Equal(FeatureStatus.Approval, loaded.Status);
        Assert.Null(loaded.PullRequestUrl);
        Assert.Equal(_clock.UtcNow, loaded.StatusChangedAt);
        var log = _db.FeatureLogs.Single();
        Assert.Equal("Moved from Implementation to Approval by the operator.", log.Content);
        Assert.Null(log.AgentId);
    }

    [Fact]
    public void ManualMove_ToApproval_NoPullRequest_WarnsNoneWillBeCreated()
    {
        var feature = Implementation();

        var result = Workflow.ManualMove(feature.Id, FeatureStatus.Approval, false, false, confirmed: false);

        Assert.Contains("No pull request will be created", result.Warning);
    }

    [Fact]
    public void ManualMove_ToComplete_Unconfirmed_WarnsAboutSkippingApproval()
    {
        var feature = Implementation("https://github.com/o/r/pull/1");

        var result = Workflow.ManualMove(feature.Id, FeatureStatus.Complete, pullRequestMerged: true, false, confirmed: false);

        Assert.Contains("skips Approval", result.Warning);
    }

    [Fact]
    public void ManualMove_ToComplete_UnmergedPr_KeepsNotMergedWarning()
    {
        var feature = Implementation("https://github.com/o/r/pull/1");

        var result = Workflow.ManualMove(feature.Id, FeatureStatus.Complete, pullRequestMerged: false, false, confirmed: false);

        Assert.Contains(FeatureWorkflow.PullRequestNotMerged, result.Warning);
    }

    [Fact]
    public void ManualMove_ToComplete_NoPullRequest_WarnsCopyMayNotRecycle()
    {
        var feature = Implementation();

        var result = Workflow.ManualMove(feature.Id, FeatureStatus.Complete, false, false, confirmed: false);

        Assert.Contains("No pull request exists", result.Warning);
    }

    [Fact]
    public void ManualMove_ActiveRunOrRequest_WarnsBeforeMoving()
    {
        var feature = Implementation("https://github.com/o/r/pull/1");

        var result = Workflow.ManualMove(feature.Id, FeatureStatus.Approval, false, hasActiveRunOrRequest: true, confirmed: false);

        Assert.Contains("agent is running or a run is requested", result.Warning);
        Assert.Equal(FeatureStatus.Implementation, _db.Features.Single().Status);
    }

    [Fact]
    public void ManualMove_ToComplete_Confirmed_SetsCompleteDateAndMarksCleanup()
    {
        var feature = Implementation(withRepo: true);

        var result = Workflow.ManualMove(feature.Id, FeatureStatus.Complete, false, false, confirmed: true);

        Assert.True(result.Ok, result.Error);
        var loaded = _db.Features.Single();
        Assert.Equal(FeatureStatus.Complete, loaded.Status);
        Assert.Equal(_clock.UtcNow, loaded.CompleteDate);
        var repo = _db.Repos.Single();
        Assert.Equal(RepoCleanupStatus.Pending, repo.CleanupStatus);
        Assert.Equal(feature.Id, repo.CleanupFeatureId);
    }

    [Fact]
    public void ManualMove_ToComplete_LastOpenFeature_RollsWorkItemToComplete()
    {
        var feature = Implementation();

        Workflow.ManualMove(feature.Id, FeatureStatus.Complete, false, false, confirmed: true);

        Assert.Equal(WorkItemStatus.Complete, _db.WorkItems.Single().Status);
    }

    [Fact]
    public void ManualMove_ToApproval_WorkItemStaysInProgress()
    {
        var feature = Implementation();

        Workflow.ManualMove(feature.Id, FeatureStatus.Approval, false, false, confirmed: true);

        Assert.Equal(WorkItemStatus.InProgress, _db.WorkItems.Single().Status);
    }

    [Theory]
    [InlineData(FeatureStatus.Planning, FeatureStatus.Approval)]
    [InlineData(FeatureStatus.Implementation, FeatureStatus.Planning)]
    [InlineData(FeatureStatus.Approval, FeatureStatus.Complete)]
    public void ManualMove_FromNonImplementationOrOtherTarget_Fails(FeatureStatus from, FeatureStatus target)
    {
        var (_, _, feature) = Seed.Feature(_db, from, AutomationLevel.None);

        var unconfirmed = Workflow.ManualMove(feature.Id, target, false, false, confirmed: false);
        var confirmed = Workflow.ManualMove(feature.Id, target, false, false, confirmed: true);

        Assert.NotNull(unconfirmed.Error);
        Assert.NotNull(confirmed.Error);
        Assert.Equal(from, _db.Features.Single().Status);
    }

    private AgentRun OpenRun(Feature feature, AgentRunKind kind = AgentRunKind.StepAgent, FeatureStatus? status = null)
    {
        var run = new AgentRun { Kind = kind, FeatureId = feature.Id, Status = status ?? feature.Status, StartedAt = _clock.UtcNow };
        _db.AgentRuns.Add(run);
        _db.SaveChanges();
        return run;
    }

    [Fact]
    public void LateComplete_AfterManualMove_IsRejectedAndFeatureKeepsStatus()
    {
        var (_, _, feature) = Seed.Feature(_db, FeatureStatus.Planning, AutomationLevel.None);
        var run = OpenRun(feature);
        feature.Status = FeatureStatus.Approval;
        _db.SaveChanges();

        var result = new AgentRunReporter(_db, _clock).Complete(run.Id, "planned");

        Assert.False(result.Ok);
        Assert.Equal(FeatureStatus.Approval, _db.Features.Single().Status);
        var stored = _db.AgentRuns.Single();
        Assert.True(stored.Reported);
        Assert.Equal(AgentRunOutcome.Canceled, stored.Outcome);
        Assert.Contains(_db.FeatureLogs, l => l.Type == LogType.Comment && l.Content!.Contains("late report from the Planning run was ignored"));
    }

    [Fact]
    public void LateCompleteImplementation_AfterManualMove_IsRejected()
    {
        var feature = Implementation();
        var run = OpenRun(feature);
        Workflow.ManualMove(feature.Id, FeatureStatus.Approval, false, false, confirmed: true);

        var result = new AgentRunReporter(_db, _clock).CompleteImplementation(run.Id, "[WI-1] - Logo", "Body", "john/feature/logo");

        Assert.False(result.Ok);
        Assert.DoesNotContain(_db.FeatureDocs, d => d.Type == FileType.PRDossier);
        Assert.Null(_db.Features.Single().Branch);
        Assert.Equal(FeatureStatus.Approval, _db.Features.Single().Status);
    }

    /// <summary>PR #16 security review 1: a reported branch must be a plain ref name; nothing is stored otherwise.</summary>
    [Theory]
    [InlineData("feat$(curl${IFS}x|sh)")]
    [InlineData("feat;rm")]
    [InlineData("-x")]
    [InlineData("a..b")]
    public void CompleteImplementation_UnsafeBranch_IsRejected(string branch)
    {
        var feature = Implementation();
        var run = OpenRun(feature);

        var result = new AgentRunReporter(_db, _clock).CompleteImplementation(run.Id, "[WI-1] - Logo", "Body", branch);

        Assert.False(result.Ok);
        Assert.Contains("letters, digits", result.Error);
        Assert.Null(_db.Features.Single().Branch);
        Assert.False(_db.AgentRuns.Single().Reported);
    }

    [Fact]
    public void LateBlock_AfterManualMove_IsRejected()
    {
        var feature = Implementation();
        var run = OpenRun(feature);
        Workflow.ManualMove(feature.Id, FeatureStatus.Complete, false, false, confirmed: true);

        var result = new AgentRunReporter(_db, _clock).Block(run.Id, "I need help");

        Assert.False(result.Ok);
        Assert.Equal(FeatureStatus.Complete, _db.Features.Single().Status);
    }

    [Fact]
    public void ReviewComment_OnApprovalFeature_StillAccepted()
    {
        var (_, _, feature) = Seed.Feature(_db, FeatureStatus.Approval, AutomationLevel.None);
        var run = OpenRun(feature, AgentRunKind.Review);
        feature.Status = FeatureStatus.Approval;
        _db.SaveChanges();

        var result = new AgentRunReporter(_db, _clock).Comment(run.Id, "Looks good");

        Assert.True(result.Ok, result.Error);
        Assert.Contains(_db.FeatureLogs, l => l.Content == "Looks good");
    }
}
