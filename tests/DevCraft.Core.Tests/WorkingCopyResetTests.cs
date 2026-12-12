using DevCraft.Core.Automation;
using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using DevCraft.Core.Workflow;

namespace DevCraft.Core.Tests;

/// <summary>The operator's coordinated, non-destructive Reset Repository and Retry cleanup (Spec D, Req 15-20).</summary>
public class WorkingCopyResetTests : IDisposable
{
    private readonly TestDirectory _dir = new();
    private readonly DevCraftDbContext _db;
    private readonly FakeGitInspector _git = new();
    private readonly FakeAgentLauncher _launcher = new();
    private readonly FakeClock _clock = new();
    private readonly RepoGroup _group;
    private readonly Project _api;
    private readonly Project _web;
    private readonly Repo _apiCopy;
    private readonly Repo _webCopy;
    private readonly string _apiPath = Path.Combine("/a", "api");

    public WorkingCopyResetTests()
    {
        _db = _dir.CreateContext();
        _group = new RepoGroup { Name = "A", Path = "/a" };
        _api = new Project { Name = "Api", RemoteRepoUrl = "https://example.test/api" };
        _web = new Project { Name = "Web", RemoteRepoUrl = "https://example.test/web" };
        _apiCopy = new Repo { Project = _api, RepoGroup = _group, FolderName = "api" };
        _webCopy = new Repo { Project = _web, RepoGroup = _group, FolderName = "web" };
        _db.Repos.AddRange(_apiCopy, _webCopy);
        _db.SaveChanges();
    }

    public void Dispose()
    {
        _db.Dispose();
        _dir.Dispose();
    }

    private AutomationEngine Engine() => new(_db, new AutomationOptions { DataFolder = _dir.Path, Pause = _ => { } }, _clock, _launcher, _launcher, _git,
        new PullRequestService(new FakeShellRunner()), new AgentPromptBuilder(new AutomationOptions { DataFolder = _dir.Path }));

    private WorkingCopyReset Reset()
    {
        var engine = Engine();
        return new WorkingCopyReset(_db, _git, "", _clock, id => engine.StopRuns(id, null));
    }

    private Feature AddFeature(Project project, Repo? repo, int number, FeatureStatus status = FeatureStatus.Implementation, WorkItem? workItem = null, string? branch = null)
    {
        workItem ??= new WorkItem { Name = "Item " + number, Number = number, Status = WorkItemStatus.InProgress, AutomationLevel = AutomationLevel.Full };
        var feature = new Feature { Name = "Feature " + number, Project = project, WorkItem = workItem, Repo = repo, Status = status, Branch = branch };
        _db.Features.Add(feature);
        _db.SaveChanges();
        return feature;
    }

    private AgentRun AddOpenRun(Feature feature, AgentRunKind kind = AgentRunKind.StepAgent, string? workingDirectory = null)
    {
        var run = new AgentRun { Kind = kind, FeatureId = feature.Id, Status = feature.Status, StartedAt = _clock.UtcNow, WorkingDirectory = workingDirectory };
        RunSessions.Store(run, _launcher.Start(new AgentLaunch(run.Id, new AgentSystem(), "m", null, "/", "p", "l")));
        _db.AgentRuns.Add(run);
        feature.IsActive = kind != AgentRunKind.Review;
        _db.SaveChanges();
        return run;
    }

    [Fact]
    public void Preview_ListsHoldersEffectsAndState()
    {
        var feature = AddFeature(_api, _apiCopy, 1, branch: "john/feature/wi-1");
        AddOpenRun(feature);
        _git.Branches[_apiPath] = "john/feature/wi-1";

        var preview = Reset().Preview(_apiCopy.Id)!;

        Assert.Equal(_apiPath, preview.Path);
        Assert.Equal("john/feature/wi-1", preview.Branch);
        Assert.Equal("main", preview.BaseBranch);
        var holder = Assert.Single(preview.Holders);
        Assert.Equal(CopyHolderKind.Writes, holder.Kind);
        Assert.True(holder.IsActive);
        Assert.Empty(preview.Blockers);
        Assert.Contains(preview.Effects, e => e.Contains("stop") && e.Contains("Feature 1"));
        Assert.Contains(preview.Effects, e => e.Contains("Unblock"));
        Assert.Empty(_git.Resets);
        Assert.Equal(FeatureStatus.Implementation, _db.Features.Single().Status);
    }

    [Fact]
    public void Reset_NotConfirmed_NeedsConfirmationAndChangesNothing()
    {
        var feature = AddFeature(_api, _apiCopy, 2);
        AddOpenRun(feature);

        var result = Reset().Reset(_apiCopy.Id, confirmed: false);

        Assert.NotNull(result.Warning);
        Assert.Contains("Feature 2", result.Warning);
        Assert.Empty(_git.Resets);
        Assert.Empty(_launcher.Stopped);
        Assert.Equal(_apiCopy.Id, _db.Features.Single().RepoId);
    }

    [Fact]
    public void Reset_CleanUnheldCopy_ReturnsToBaseAndClearsState()
    {
        _git.Branches[_apiPath] = "main";
        RepoCleanup.MarkFailed(_apiCopy, "old failure", _clock.UtcNow);
        _db.SaveChanges();

        var result = Reset().Reset(_apiCopy.Id, confirmed: true);

        Assert.True(result.Ok, result.Error);
        Assert.Equal([(_apiPath, "main")], _git.Resets);
        Assert.Equal(RepoCleanupStatus.None, _db.Repos.Single(r => r.Id == _apiCopy.Id).CleanupStatus);
        Assert.NotNull(new RepoAvailability(_db, _git, "").FindGroup([_api.Id], [], new TickReport()));
    }

    [Fact]
    public void Reset_ReferenceOnlyReservation_RefusedWithRecovery()
    {
        var reader = new WorkItem { Name = "Reader", Number = 3, Status = WorkItemStatus.InProgress };
        reader.Projects.Add(new WorkItemProject { Project = _api, Writes = false });
        AddFeature(_web, _webCopy, 3, workItem: reader);

        var result = Reset().Reset(_apiCopy.Id, confirmed: true);

        Assert.False(result.Ok);
        Assert.Contains("WI-3", result.Error);
        Assert.Empty(_git.Resets);
        Assert.Empty(_launcher.Stopped);
    }

    [Fact]
    public void Reset_SameGroupConstraint_RefusedNamingWorkItem()
    {
        var item = new WorkItem { Name = "Both", Number = 4, Status = WorkItemStatus.InProgress };
        AddFeature(_api, _apiCopy, 4, workItem: item);
        AddFeature(_web, _webCopy, 5, workItem: item);

        var result = Reset().Reset(_apiCopy.Id, confirmed: true);

        Assert.False(result.Ok);
        Assert.Contains("WI-4", result.Error);
        Assert.Contains("cancel or complete", result.Error);
        Assert.Empty(_git.Resets);
        Assert.All(_db.Features.ToList(), f => Assert.NotNull(f.RepoId));
    }

    [Fact]
    public void Reset_SiblingFeaturesOnSameCopy_AllBlockedNotRefused()
    {
        var item = new WorkItem { Name = "Siblings", Number = 6, Status = WorkItemStatus.InProgress };
        AddFeature(_api, _apiCopy, 6, workItem: item);
        AddFeature(_api, _apiCopy, 7, FeatureStatus.Research, workItem: item);

        var result = Reset().Reset(_apiCopy.Id, confirmed: true);

        Assert.True(result.Ok, result.Error);
        Assert.All(_db.Features.ToList(), f =>
        {
            Assert.Null(f.RepoId);
            Assert.Equal(FeatureStatus.Blocked, f.Status);
        });
    }

    [Fact]
    public void Reset_Dirty_RefusedPointsToMakeSafe()
    {
        AddFeature(_api, _apiCopy, 8, branch: "john/feature/wi-8");
        _git.Branches[_apiPath] = "john/feature/wi-8";
        _git.Dirty.Add(_apiPath);

        var result = Reset().Reset(_apiCopy.Id, confirmed: true);

        Assert.False(result.Ok);
        Assert.Contains("Make safe and release", result.Error);
        Assert.Empty(_git.Resets);
        Assert.NotNull(_db.Features.Single().RepoId);
    }

    [Fact]
    public void Reset_Unpushed_RefusedWithManualSteps()
    {
        _git.Branches[_apiPath] = "operator/experiment";
        _git.Unpushed[_apiPath] = 3;

        var result = Reset().Reset(_apiCopy.Id, confirmed: true);

        Assert.False(result.Ok);
        Assert.Contains("3 commit", result.Error);
        Assert.Contains("push", result.Error);
        Assert.Empty(_git.Resets);
    }

    /// <summary>PR #16 review S2: unreadable remotes are not "local-only"; Reset refuses rather than discarding unpushed work.</summary>
    [Fact]
    public void Reset_UnreadableRemotes_Refused()
    {
        _git.Branches[_apiPath] = "operator/experiment";
        _git.Unpushed[_apiPath] = 3;
        _git.UnreadableRemotes.Add(_apiPath);

        var result = Reset().Reset(_apiCopy.Id, confirmed: true);

        Assert.False(result.Ok);
        Assert.Contains("could not read the repository's remotes", result.Error);
        Assert.Empty(_git.Resets);
    }

    [Fact]
    public void Reset_MissingOrUnrootedPath_Refused()
    {
        _git.Missing.Add(_apiPath);
        _group.Path = "relative/path";
        var webPath = Path.Combine("relative/path", "web");
        _db.SaveChanges();

        var missing = Reset().Reset(_apiCopy.Id, confirmed: true);
        var unrooted = Reset().Reset(_webCopy.Id, confirmed: true);

        Assert.False(missing.Ok);
        Assert.False(unrooted.Ok);
        Assert.Contains("full path", unrooted.Error);
        Assert.Empty(_git.Resets);
        Assert.DoesNotContain(webPath, _git.Clones.Select(c => c.Path));
    }

    [Fact]
    public void Reset_ActiveWork_StopsRunClearsAssignmentAndBlocks()
    {
        var feature = AddFeature(_api, _apiCopy, 9, branch: "john/feature/wi-9");
        feature.PullRequestUrl = "https://github.com/o/r/pull/9";
        feature.RunRequested = true;
        _db.FeatureDocs.Add(new FeatureDoc { FeatureId = feature.Id, Type = FileType.Spec, Contents = "spec" });
        new FeatureWorkflow(_db, _clock).Comment(feature.Id, LogAuthor.Operator, "earlier note");
        var run = AddOpenRun(feature);
        _git.Branches[_apiPath] = "john/feature/wi-9";

        var result = Reset().Reset(_apiCopy.Id, confirmed: true);

        Assert.True(result.Ok, result.Error);
        var closed = _db.AgentRuns.Single(r => r.Id == run.Id);
        Assert.Equal(AgentRunOutcome.Canceled, closed.Outcome);
        Assert.Contains(run.ProcessId!.Value, _launcher.Stopped);
        var loaded = _db.Features.Single();
        Assert.False(loaded.IsActive);
        Assert.False(loaded.RunRequested);
        Assert.Null(loaded.RepoId);
        Assert.Equal(FeatureStatus.Blocked, loaded.Status);
        Assert.Equal("john/feature/wi-9", loaded.Branch);
        Assert.Equal("https://github.com/o/r/pull/9", loaded.PullRequestUrl);
        Assert.Equal("spec", _db.FeatureDocs.Single().Contents);
        Assert.Contains(_db.FeatureLogs, l => l.Content == "earlier note");
        Assert.Contains(_db.FeatureLogs, l => l.Type == LogType.Block && l.Content!.Contains("reset by the operator") && l.Content.Contains("Unblock"));
    }

    [Fact]
    public void Reset_ActiveWork_UnrelatedRepoAndFeatureUntouched()
    {
        AddFeature(_api, _apiCopy, 10);
        var other = AddFeature(_web, _webCopy, 11);
        var otherRun = AddOpenRun(other);

        Reset().Reset(_apiCopy.Id, confirmed: true);

        var loaded = _db.Features.Single(f => f.Id == other.Id);
        Assert.Equal(_webCopy.Id, loaded.RepoId);
        Assert.Equal(FeatureStatus.Implementation, loaded.Status);
        Assert.Null(_db.AgentRuns.Single(r => r.Id == otherRun.Id).EndedAt);
        Assert.DoesNotContain(_git.Resets, r => r.Path == Path.Combine("/a", "web"));
    }

    [Fact]
    public void Reset_AlreadyBlockedHolder_AddsCommentAndUnblockRestoresOriginalStatus()
    {
        var feature = AddFeature(_api, _apiCopy, 12, FeatureStatus.Research);
        var workflow = new FeatureWorkflow(_db, _clock);
        workflow.Block(feature.Id, LogAuthor.Operator, "original question");

        var result = Reset().Reset(_apiCopy.Id, confirmed: true);
        var unblocked = workflow.Unblock(feature.Id, null);

        Assert.True(result.Ok, result.Error);
        Assert.Single(_db.FeatureLogs.Where(l => l.Type == LogType.Block));
        Assert.Contains(_db.FeatureLogs, l => l.Type == LogType.Comment && l.Content!.Contains("reset by the operator"));
        Assert.True(unblocked.Ok);
        Assert.Equal(FeatureStatus.Research, _db.Features.Single().Status);
    }

    [Fact]
    public void Reset_AgentLeftTreeDirty_BlocksKeepsCopyAndQuarantines()
    {
        var feature = AddFeature(_api, _apiCopy, 13, branch: "john/feature/wi-13");
        AddOpenRun(feature);
        _git.Branches[_apiPath] = "john/feature/wi-13";
        _launcher.OnStop = _ => _git.Dirty.Add(_apiPath);

        var result = Reset().Reset(_apiCopy.Id, confirmed: true);

        Assert.False(result.Ok);
        Assert.Contains("uncommitted changes", result.Error);
        var loaded = _db.Features.Single();
        Assert.Equal(FeatureStatus.Blocked, loaded.Status);
        Assert.Equal(_apiCopy.Id, loaded.RepoId);
        Assert.Equal(RepoCleanupStatus.Failed, _db.Repos.Single(r => r.Id == _apiCopy.Id).CleanupStatus);
        Assert.Empty(_git.Resets);
    }

    [Fact]
    public void Reset_CheckoutFails_ReportsCheckoutFailure()
    {
        AddFeature(_api, _apiCopy, 14);
        _git.ResetOutcomes[_apiPath] = GitSyncOutcome.CheckoutFailed;

        var result = Reset().Reset(_apiCopy.Id, confirmed: true);

        Assert.False(result.Ok);
        Assert.Contains("git checkout", result.Error);
        Assert.Equal(RepoCleanupStatus.Failed, _db.Repos.Single(r => r.Id == _apiCopy.Id).CleanupStatus);
        Assert.Equal(FeatureStatus.Blocked, _db.Features.Single().Status);
    }

    [Fact]
    public void Reset_PullFails_ReportsPullFailureAndStaysFailed()
    {
        AddFeature(_api, _apiCopy, 15);
        _git.ResetOutcomes[_apiPath] = GitSyncOutcome.PullFailed;

        var result = Reset().Reset(_apiCopy.Id, confirmed: true);

        Assert.False(result.Ok);
        Assert.Contains("git pull --ff-only failed", result.Error);
        Assert.DoesNotContain("git checkout", result.Error);
        Assert.Equal(RepoCleanupStatus.Failed, _db.Repos.Single(r => r.Id == _apiCopy.Id).CleanupStatus);
        Assert.Null(_db.Features.Single().RepoId);
        Assert.Equal(FeatureStatus.Blocked, _db.Features.Single().Status);
    }

    [Fact]
    public void Retry_FailedCopyNowFixed_Clears()
    {
        RepoCleanup.MarkFailed(_apiCopy, "diverged", _clock.UtcNow);
        _db.SaveChanges();

        var result = Reset().Retry(_apiCopy.Id);

        Assert.True(result.Ok, result.Error);
        Assert.Equal(RepoCleanupStatus.None, _db.Repos.Single(r => r.Id == _apiCopy.Id).CleanupStatus);
    }

    [Fact]
    public void Retry_StillFailing_StaysFailed()
    {
        RepoCleanup.MarkFailed(_apiCopy, "diverged", _clock.UtcNow);
        _db.SaveChanges();
        _git.ResetOutcomes[_apiPath] = GitSyncOutcome.Diverged;

        var first = Reset().Retry(_apiCopy.Id);
        var second = Reset().Retry(_apiCopy.Id);

        Assert.False(first.Ok);
        Assert.False(second.Ok);
        Assert.Equal(RepoCleanupStatus.Failed, _db.Repos.Single(r => r.Id == _apiCopy.Id).CleanupStatus);
    }

    [Fact]
    public void Retry_WithOpenHolder_RefusedPointsToReset()
    {
        var feature = AddFeature(_api, _apiCopy, 16);
        var run = AddOpenRun(feature);
        RepoCleanup.MarkFailed(_apiCopy, "dirty", _clock.UtcNow);
        _db.SaveChanges();

        var result = Reset().Retry(_apiCopy.Id);

        Assert.False(result.Ok);
        Assert.Contains("WI-16", result.Error);
        Assert.Contains("Reset Repository", result.Error);
        Assert.Empty(_git.Resets);
        Assert.Null(_db.AgentRuns.Single(r => r.Id == run.Id).EndedAt);
        Assert.Equal(_apiCopy.Id, _db.Features.Single().RepoId);
        Assert.Equal(FeatureStatus.Implementation, _db.Features.Single().Status);
        Assert.Equal(RepoCleanupStatus.Failed, _db.Repos.Single(r => r.Id == _apiCopy.Id).CleanupStatus);
    }

    private (Repo PrCopy, AgentRun Review) ReviewInPrCopy()
    {
        var prGroup = new RepoGroup { Name = "PR", Path = "/pr", ForPrs = true };
        var prCopy = new Repo { Project = _api, RepoGroup = prGroup, FolderName = "api" };
        _db.Repos.Add(prCopy);
        var feature = AddFeature(_api, null, 17, FeatureStatus.Approval);
        var review = AddOpenRun(feature, AgentRunKind.Review, Path.Combine("/pr", "api"));
        return (prCopy, review);
    }

    [Fact]
    public void Reset_ReviewRunningInPrCopy_RefusedNothingChanged()
    {
        var (prCopy, review) = ReviewInPrCopy();

        var result = Reset().Reset(prCopy.Id, confirmed: true);

        Assert.False(result.Ok);
        Assert.Contains("review", result.Error);
        Assert.Contains("WI-17", result.Error);
        Assert.Null(_db.AgentRuns.Single(r => r.Id == review.Id).EndedAt);
        Assert.Empty(_git.Resets);
    }

    [Fact]
    public void Retry_ReviewRunningInPrCopy_Refused()
    {
        var (prCopy, review) = ReviewInPrCopy();
        RepoCleanup.MarkFailed(prCopy, "diverged", _clock.UtcNow);
        _db.SaveChanges();

        var result = Reset().Retry(prCopy.Id);

        Assert.False(result.Ok);
        Assert.Null(_db.AgentRuns.Single(r => r.Id == review.Id).EndedAt);
        Assert.Empty(_git.Resets);
    }

    [Fact]
    public void Reset_ConfirmedWithStaleHolders_NeedsConfirmationAndChangesNothing()
    {
        _git.Branches[_apiPath] = "main";
        // The operator confirmed a preview with no holders; a tick then gave the copy to Feature 20.
        AddFeature(_api, _apiCopy, 20);
        var reset = Reset();

        var result = reset.Reset(_apiCopy.Id, confirmed: true, expectedFeatureIds: []);

        Assert.NotNull(result.Warning);
        Assert.Contains("changed", result.Warning);
        Assert.Contains("Feature 20", result.Warning);
        Assert.Empty(_git.Resets);
        Assert.Equal(_apiCopy.Id, _db.Features.Single().RepoId);
        Assert.False(reset.Changed);
    }

    [Fact]
    public void Reset_ConfirmedWithMatchingHolders_Resets()
    {
        _git.Branches[_apiPath] = "main";
        var feature = AddFeature(_api, _apiCopy, 21);

        var result = Reset().Reset(_apiCopy.Id, confirmed: true, expectedFeatureIds: [feature.Id]);

        Assert.True(result.Ok, result.Error);
        Assert.Single(_git.Resets);
        Assert.Equal(FeatureStatus.Blocked, _db.Features.Single().Status);
    }

    [Fact]
    public void Reset_RefusedByBlocker_ReportsNoChange()
    {
        _git.Dirty.Add(_apiPath);
        var reset = Reset();

        var result = reset.Reset(_apiCopy.Id, confirmed: true);

        Assert.NotNull(result.Error);
        Assert.False(reset.Changed);
    }

    [Fact]
    public void Reset_PullFails_ReportsChangeAndCleanupFailure()
    {
        _git.Branches[_apiPath] = "main";
        _git.ResetOutcomes[_apiPath] = GitSyncOutcome.PullFailed;
        var reset = Reset();

        reset.Reset(_apiCopy.Id, confirmed: true);

        Assert.True(reset.Changed);
        var failure = Assert.Single(reset.Report.CleanupFailures);
        Assert.Equal(_apiPath, failure.Path);
        Assert.True(failure.Changed);
    }

    [Fact]
    public void Retry_FailedCopyNowFixed_ReportsRecovery()
    {
        _git.Branches[_apiPath] = "main";
        RepoCleanup.MarkFailed(_apiCopy, "pull failed", _clock.UtcNow);
        _db.SaveChanges();
        var reset = Reset();

        var result = reset.Retry(_apiCopy.Id);

        Assert.True(result.Ok, result.Error);
        Assert.True(reset.Changed);
        Assert.Equal([_apiPath], reset.Report.RecoveredCopies);
    }

    [Fact]
    public void Retry_NothingToRetry_ReportsNoChange()
    {
        var reset = Reset();

        reset.Retry(_apiCopy.Id);

        Assert.False(reset.Changed);
    }

    /// <summary>TEST-308 (WI-145 R12): a copy being prepared for a review has no run yet, and is held all the same.</summary>
    [Fact]
    public void ACopyReservedForAReviewIsHeld()
    {
        var feature = AddFeature(_web, null, 1, FeatureStatus.Approval);
        var folders = new ReviewFolders();
        folders.TryReserve(feature.Id, _apiCopy.Id, _apiPath, "1111111111111111111111111111111111111111");
        _git.Branches[_apiPath] = "main";
        var reset = new WorkingCopyReset(_db, _git, "", _clock, _ => { }, folders);

        Assert.NotEmpty(reset.Preview(_apiCopy.Id)!.Holders);
        Assert.False(reset.Reset(_apiCopy.Id, true, null).Ok);
        Assert.False(reset.UpdateFromRemote(_apiCopy.Id).Ok);
        Assert.Contains(new RepoGroupDetails(_db, _git, "", folders).Build(_group.Id)!.Repos.Single(r => r.RepoId == _apiCopy.Id).Holders, _ => true);
    }
}
