using Microsoft.EntityFrameworkCore;
using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using DevCraft.Core.Git;

namespace DevCraft.Core.Tests.LocalGit;

/// <summary>
/// Merge Locally on real Git (WI-143 R10, TEST-096 to TEST-114): preview, preflight, `merge --no-ff` of the reviewed commit, the
/// recorded outcome, completion, and recognition of a merge made by hand. Nothing is ever aborted, reset or stashed.
/// </summary>
public sealed class LocalMergeTests : IDisposable
{
    private readonly GitSandbox _sandbox = new();
    private readonly TestDirectory _dir = new();
    private readonly DevCraftDbContext _db;
    private readonly FakeClock _clock = new();

    public LocalMergeTests() => _db = _dir.CreateContext();

    public void Dispose()
    {
        _db.Dispose();
        _dir.Dispose();
        _sandbox.Dispose();
    }

    public TweakedLocalGit Git { get; } = new();

    private LocalMerge Merger(string? configuredBase = null) => new(_db, Git, _clock, configuredBase);

    /// <summary>An Approval Feature on <c>feature/x</c> with one reviewed commit beyond <paramref name="baseBranch"/>.</summary>
    private (Feature Feature, string Copy) Approved(string baseBranch = "main", bool remote = false)
    {
        var name = "solo" + Guid.NewGuid().ToString("N")[..6];
        var copy = remote ? _sandbox.Clone(_sandbox.CreateRemote(name + "-remote", baseBranch), name) : _sandbox.CreateLocalOnly(name, baseBranch);
        _sandbox.Must(copy, "checkout", "-b", "feature/x");
        _sandbox.Commit(copy, "work.txt", "work\n", "Feature work");
        var project = new Project { Name = name, RemoteRepoUrl = "" };
        var group = new RepoGroup { Name = "G" + name, Path = _sandbox.Root, SortOrder = 1 };
        var feature = new Feature
        {
            Name = "Solo", Status = FeatureStatus.Approval, Project = project, Branch = "feature/x",
            WorkItem = new WorkItem { Name = "W", Number = Random.Shared.Next(1, 1_000_000), Status = WorkItemStatus.InProgress },
            Repo = new Repo { Project = project, RepoGroup = group, FolderName = name },
            ReviewedCommit = _sandbox.Head(copy),
            StatusChangedAt = _clock.UtcNow,
        };
        _db.Features.Add(feature);
        _db.SaveChanges();
        return (feature, copy);
    }

    private int MergeCommitsOn(string copy, string branch) =>
        _sandbox.Must(copy, "rev-list", "--merges", branch).Split('\n', StringSplitOptions.RemoveEmptyEntries).Length;

    [Fact]
    public void PreviewShowsRepoBranchBaseCommitAndMethod()
    {
        var (feature, copy) = Approved();

        var outcome = Merger().Merge(feature.Id, confirmed: false, expectedCommit: null);

        Assert.Equal(LocalMergeOutcomeKind.Preview, outcome.Kind);
        Assert.Equal(new LocalMergeTarget(copy, "feature/x", "main", _sandbox.Head(copy), _sandbox.Head(copy)), outcome.Target);
        Assert.Contains($"git merge --no-ff {_sandbox.Head(copy)}", outcome.Message);
        Assert.Contains("completes the Feature", outcome.Message);
        Assert.Empty(Git.Writes);
        Assert.Equal("feature/x", _sandbox.Branch(copy));
    }

    [Theory]
    [InlineData("main")]
    [InlineData("master")]
    public void ConfirmedMergeCreatesMergeCommitAndCompletes(string baseBranch)
    {
        var (feature, copy) = Approved(baseBranch);
        var reviewed = _sandbox.Head(copy);
        _sandbox.Must(copy, "checkout", baseBranch);
        _sandbox.Commit(copy, "base.txt", "base\n", "Base moved on");
        _sandbox.Must(copy, "checkout", "feature/x");

        var outcome = Merger().Merge(feature.Id, confirmed: true, expectedCommit: reviewed);

        Assert.Equal(LocalMergeOutcomeKind.Merged, outcome.Kind);
        Assert.Equal(baseBranch, _sandbox.Branch(copy));
        Assert.Equal(reviewed, _sandbox.Must(copy, "rev-parse", "HEAD^2").Trim());
        var after = _db.Features.Single(f => f.Id == feature.Id);
        Assert.Equal(LocalMergeStatus.Merged, after.LocalMergeStatus);
        Assert.Equal(_sandbox.Head(copy), after.MergeTargetCommit);
        Assert.Equal(_clock.UtcNow, after.MergedAt);
        Assert.Equal(FeatureStatus.Complete, after.Status);
        Assert.Equal(reviewed, _sandbox.Must(copy, "rev-parse", "feature/x").Trim());
    }

    [Fact]
    public void FastForwardPossibleStillMakesMergeCommit()
    {
        var (feature, copy) = Approved();
        var reviewed = _sandbox.Head(copy);

        Merger().Merge(feature.Id, confirmed: true, expectedCommit: reviewed);

        Assert.Equal(1, MergeCommitsOn(copy, "main"));
        Assert.Equal(reviewed, _sandbox.Must(copy, "rev-parse", "main^2").Trim());
    }

    [Fact]
    public void RefusedOutsideApprovalOrWithOpenRun()
    {
        var (feature, copy) = Approved();
        _db.AgentRuns.Add(new AgentRun { FeatureId = feature.Id, Kind = AgentRunKind.Review, Status = FeatureStatus.Approval, StartedAt = _clock.UtcNow });
        _db.SaveChanges();

        var running = Merger().Merge(feature.Id, confirmed: true, expectedCommit: _sandbox.Head(copy));
        feature.Status = FeatureStatus.Implementation;
        _db.SaveChanges();
        var notApproval = Merger().Merge(feature.Id, confirmed: false, expectedCommit: null);

        Assert.Equal(LocalMergeOutcomeKind.Refused, running.Kind);
        Assert.Contains("run", running.Message);
        Assert.Equal(LocalMergeOutcomeKind.Refused, notApproval.Kind);
        Assert.Contains("Approval", notApproval.Message);
        Assert.Empty(Git.Writes);
    }

    [Fact]
    public void RefusedForRemoteBackedRepo()
    {
        var (feature, copy) = Approved(remote: true);

        var outcome = Merger().Merge(feature.Id, confirmed: true, expectedCommit: _sandbox.Head(copy));

        Assert.Equal(LocalMergeOutcomeKind.Refused, outcome.Kind);
        Assert.Contains("has a remote", outcome.Message);
        Assert.Empty(Git.Writes);
    }

    /// <summary>A moved tip is refused; the binding is left for the engine to clear, so a preview writes nothing (PR #16 review nit).</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void StaleReviewedCommitRefusedWithoutWriting(bool confirmed)
    {
        var (feature, copy) = Approved();
        var reviewed = feature.ReviewedCommit;
        _sandbox.Commit(copy, "late.txt", "late\n", "Late change");

        var outcome = Merger().Merge(feature.Id, confirmed, expectedCommit: _sandbox.Head(copy));

        Assert.Equal(LocalMergeOutcomeKind.Refused, outcome.Kind);
        Assert.Contains("not been reviewed", outcome.Message);
        Assert.Equal(reviewed, _db.Features.AsNoTracking().Single(f => f.Id == feature.Id).ReviewedCommit);
        Assert.Empty(Git.Writes);
    }

    /// <summary>PR #16 review B1: a review that did not complete keeps Merge Locally closed and names the reviewer.</summary>
    [Fact]
    public void IncompleteReviewNamedAsTheReason()
    {
        var (feature, copy) = Approved();
        var system = new AgentSystem { Name = "S" + Guid.NewGuid().ToString("N")[..6] };
        var reviewer = new ReviewAgent { Name = "Security", Active = true, System = system, Model = new AgentSystemModel { Name = "m", Value = "m", AgentSystem = system } };
        _db.AgentRuns.Add(new AgentRun
        {
            Kind = AgentRunKind.Review, FeatureId = feature.Id, ReviewAgent = reviewer, Status = FeatureStatus.Approval,
            StartedAt = _clock.UtcNow, EndedAt = _clock.UtcNow, Outcome = AgentRunOutcome.TimedOut, ReviewedCommit = _sandbox.Head(copy),
        });
        feature.ReviewedCommit = null;
        _db.SaveChanges();

        var eligibility = Merger().Eligibility(_db.Features.Single(f => f.Id == feature.Id));

        Assert.False(eligibility.CanMerge);
        Assert.Contains("review by Security", eligibility.Reason);
        Assert.Contains("did not complete; Run it again", eligibility.Reason);
    }

    /// <summary>PR #16 security review 2: the verified commit is merged even if the branch moves after the checks.</summary>
    [Fact]
    public void BranchMovedAfterChecksMergesTheVerifiedCommit()
    {
        var (feature, copy) = Approved();
        var reviewed = feature.ReviewedCommit!;
        string? late = null;
        Git.BeforeMerge = () =>
        {
            late = _sandbox.Must(copy, "commit-tree", reviewed + "^{tree}", "-p", reviewed, "-m", "Unreviewed").Trim();
            _sandbox.Must(copy, "branch", "-f", "feature/x", late);
        };

        var outcome = Merger().Merge(feature.Id, confirmed: true, expectedCommit: reviewed);

        Assert.Equal(LocalMergeOutcomeKind.Merged, outcome.Kind);
        Assert.Equal(reviewed, _sandbox.Must(copy, "rev-parse", "HEAD^2").Trim());
        Assert.NotEqual(0, _sandbox.Run(copy, "merge-base", "--is-ancestor", late!, "main").ExitCode);
        Assert.Equal("Merge branch 'feature/x'", _sandbox.Must(copy, "log", "-1", "--format=%s").Trim());
    }

    /// <summary>PR #16 review S1: after DevCraft's merge failed, a merge made by hand is recorded as manual and never completes the Feature.</summary>
    [Fact]
    public void FailedMergeThenManualMergeRecordedAsManualByPreview()
    {
        var (feature, copy) = Approved();
        var hook = Path.Combine(copy, ".git", "hooks", "pre-merge-commit");
        File.WriteAllText(hook, "#!/bin/sh\nexit 1\n");
        if (!OperatingSystem.IsWindows())
            File.SetUnixFileMode(hook, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        Assert.Equal(LocalMergeOutcomeKind.Failed, Merger().Merge(feature.Id, confirmed: true, expectedCommit: feature.ReviewedCommit).Kind);
        File.Delete(hook);
        _sandbox.Must(copy, "commit", "--no-edit");
        _clock.Advance(TimeSpan.FromMinutes(1));

        var outcome = Merger().Merge(feature.Id, confirmed: false, expectedCommit: null);

        Assert.Equal(LocalMergeOutcomeKind.MergedManually, outcome.Kind);
        var after = _db.Features.AsNoTracking().Single(f => f.Id == feature.Id);
        Assert.Equal(LocalMergeStatus.MergedManually, after.LocalMergeStatus);
        Assert.Equal(FeatureStatus.Approval, after.Status);
    }

    /// <summary>PR #16 review S1: a preview of DevCraft's interrupted merge records nothing; the confirmed call records it.</summary>
    [Fact]
    public void InterruptedMergePreviewWritesNothingUntilConfirmed()
    {
        var (feature, copy) = Approved();
        var reviewed = feature.ReviewedCommit!;
        Merger().RecordStart(feature.Id, new LocalMergeTarget(copy, "feature/x", "main", reviewed, reviewed));
        _sandbox.Must(copy, "checkout", "main");
        _sandbox.Must(copy, "merge", "--no-ff", "--no-edit", "feature/x");

        var preview = Merger().Merge(feature.Id, confirmed: false, expectedCommit: null);

        Assert.Equal(LocalMergeOutcomeKind.Preview, preview.Kind);
        Assert.Contains("not recorded", preview.Message);
        var untouched = _db.Features.AsNoTracking().Single(f => f.Id == feature.Id);
        Assert.Equal(LocalMergeStatus.None, untouched.LocalMergeStatus);
        Assert.Equal(FeatureStatus.Approval, untouched.Status);

        var confirmed = Merger().Merge(feature.Id, confirmed: true, expectedCommit: reviewed);

        Assert.Equal(LocalMergeOutcomeKind.Merged, confirmed.Kind);
        Assert.Equal(1, MergeCommitsOn(copy, "main"));
        Assert.Empty(Git.Writes);
    }

    [Fact]
    public void ExpectedCommitMismatchRefused()
    {
        var (feature, _) = Approved();

        var outcome = Merger().Merge(feature.Id, confirmed: true, expectedCommit: "0123456789abcdef0123456789abcdef01234567");

        Assert.Equal(LocalMergeOutcomeKind.Refused, outcome.Kind);
        Assert.Contains("changed since the preview", outcome.Message);
        Assert.Empty(Git.Writes);
    }

    [Fact]
    public void DirtyTreeRefusedAndUntouched()
    {
        var (feature, copy) = Approved();
        File.WriteAllText(Path.Combine(copy, "work.txt"), "edited\n");
        var before = _sandbox.Must(copy, "status", "--porcelain");

        var outcome = Merger().Merge(feature.Id, confirmed: true, expectedCommit: feature.ReviewedCommit);

        Assert.Equal(LocalMergeOutcomeKind.Refused, outcome.Kind);
        Assert.Contains("uncommitted changes", outcome.Message);
        Assert.Equal(before, _sandbox.Must(copy, "status", "--porcelain"));
        Assert.Equal("edited\n", File.ReadAllText(Path.Combine(copy, "work.txt")));
        Assert.Empty(Git.Writes);
    }

    [Fact]
    public void ConflictReportedWithPathsAndRepoUntouched()
    {
        var (feature, copy) = Approved();
        _sandbox.Must(copy, "checkout", "main");
        _sandbox.Commit(copy, "work.txt", "base version\n", "Base edits the same file");
        _sandbox.Must(copy, "checkout", "feature/x");
        var head = _sandbox.Head(copy);

        var outcome = Merger().Merge(feature.Id, confirmed: true, expectedCommit: feature.ReviewedCommit);

        Assert.Equal(LocalMergeOutcomeKind.Refused, outcome.Kind);
        Assert.Equal(["work.txt"], outcome.Conflicts);
        Assert.Contains("Recheck", outcome.Message);
        Assert.Equal(head, _sandbox.Head(copy));
        Assert.Equal("feature/x", _sandbox.Branch(copy));
        Assert.False(File.Exists(Path.Combine(copy, ".git", "MERGE_HEAD")));
        Assert.Empty(Git.Writes);
    }

    [Fact]
    public void BaseCheckedOutInOtherWorktreeRefusedWithPath()
    {
        var (feature, copy) = Approved();
        var other = Path.Combine(_sandbox.Root, "wt-" + Guid.NewGuid().ToString("N")[..6]);
        _sandbox.Must(copy, "worktree", "add", other, "main");

        var outcome = Merger().Merge(feature.Id, confirmed: true, expectedCommit: feature.ReviewedCommit);

        Assert.Equal(LocalMergeOutcomeKind.Refused, outcome.Kind);
        Assert.Contains(Path.GetFileName(other), outcome.Message);
        Assert.Empty(Git.Writes);
    }

    [Fact]
    public void MissingBaseRefRefused()
    {
        var (feature, _) = Approved();

        var outcome = Merger("develop").Merge(feature.Id, confirmed: false, expectedCommit: null);

        Assert.Equal(LocalMergeOutcomeKind.Refused, outcome.Kind);
        Assert.Contains("develop", outcome.Message);
    }

    [Fact]
    public void AmbiguousBaseRefused()
    {
        var (feature, copy) = Approved();
        _sandbox.Must(copy, "branch", "master", "main");

        var outcome = Merger().Merge(feature.Id, confirmed: false, expectedCommit: null);

        Assert.Equal(LocalMergeOutcomeKind.Refused, outcome.Kind);
        Assert.Contains("Git.BaseBranch", outcome.Message);
    }

    [Fact]
    public void MissingIdentityRefusedBeforeMerge()
    {
        var (feature, _) = Approved();
        Git.Identity = _ => false;

        var outcome = Merger().Merge(feature.Id, confirmed: true, expectedCommit: feature.ReviewedCommit);

        Assert.Equal(LocalMergeOutcomeKind.Refused, outcome.Kind);
        Assert.Contains("user.name", outcome.Message);
        Assert.Empty(Git.Writes);
    }

    [Fact]
    public void OldGitRefusedNamingTheVersion()
    {
        var (feature, _) = Approved();
        Git.Version = new Version(2, 30, 1);

        var outcome = Merger().Merge(feature.Id, confirmed: true, expectedCommit: feature.ReviewedCommit);

        Assert.Equal(LocalMergeOutcomeKind.Refused, outcome.Kind);
        Assert.Contains("2.30.1", outcome.Message);
        Assert.Empty(Git.Writes);
    }

    [Fact]
    public void HookFailureLeavesStateRecordsFailedAndNeverAborts()
    {
        var (feature, copy) = Approved();
        var hook = Path.Combine(copy, ".git", "hooks", "pre-merge-commit");
        File.WriteAllText(hook, "#!/bin/sh\necho refused by hook >&2\nexit 1\n");
        // Git for Windows runs hooks through its own sh and needs no execute bit; Unix needs one.
        if (!OperatingSystem.IsWindows())
            File.SetUnixFileMode(hook, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

        var outcome = Merger().Merge(feature.Id, confirmed: true, expectedCommit: feature.ReviewedCommit);

        Assert.Equal(LocalMergeOutcomeKind.Failed, outcome.Kind);
        var after = _db.Features.Single(f => f.Id == feature.Id);
        Assert.Equal(LocalMergeStatus.Failed, after.LocalMergeStatus);
        Assert.Equal(FeatureStatus.Approval, after.Status);
        Assert.True(File.Exists(Path.Combine(copy, ".git", "MERGE_HEAD")));
        Assert.Contains("git merge --continue", outcome.Message);
        Assert.Contains(_db.FeatureLogs, l => l.FeatureId == feature.Id && l.Content!.Contains("git merge --continue"));
        Assert.Equal(["checkout main", $"merge --no-ff feature/x at {feature.ReviewedCommit}"], Git.Writes);
    }

    [Fact]
    public void ManualNoFfMergeRecognised()
    {
        var (feature, copy) = Approved();
        _sandbox.Must(copy, "checkout", "main");
        _sandbox.Must(copy, "merge", "--no-ff", "--no-edit", "feature/x");

        var outcome = Merger().Recheck(feature.Id);

        Assert.Equal(LocalMergeOutcomeKind.MergedManually, outcome.Kind);
        var after = _db.Features.Single(f => f.Id == feature.Id);
        Assert.Equal(LocalMergeStatus.MergedManually, after.LocalMergeStatus);
        Assert.Equal(_sandbox.Head(copy), after.MergeTargetCommit);
        Assert.Equal(FeatureStatus.Approval, after.Status);
        Assert.Contains("Complete", outcome.Message);
    }

    [Fact]
    public void ManualFastForwardMergeRecognised()
    {
        var (feature, copy) = Approved();
        _sandbox.Must(copy, "checkout", "main");
        _sandbox.Must(copy, "merge", "--ff-only", "feature/x");

        var outcome = Merger().Merge(feature.Id, confirmed: false, expectedCommit: null);

        Assert.Equal(LocalMergeOutcomeKind.MergedManually, outcome.Kind);
        Assert.Equal(LocalMergeStatus.MergedManually, _db.Features.Single(f => f.Id == feature.Id).LocalMergeStatus);
        Assert.Empty(Git.Writes);
    }

    [Fact]
    public void SquashMergeNotRecognised()
    {
        var (feature, copy) = Approved();
        _sandbox.Must(copy, "checkout", "main");
        _sandbox.Must(copy, "merge", "--squash", "feature/x");
        _sandbox.Must(copy, "commit", "-m", "Squashed");

        var outcome = Merger().Recheck(feature.Id);

        Assert.NotEqual(LocalMergeOutcomeKind.MergedManually, outcome.Kind);
        Assert.Equal(LocalMergeStatus.None, _db.Features.Single(f => f.Id == feature.Id).LocalMergeStatus);
    }

    [Fact]
    public void RestartThenRetryReadsRealState()
    {
        var (feature, copy) = Approved();
        var reviewed = feature.ReviewedCommit!;
        // The merge ran and the service stopped before recording it: the start entry exists, the result does not.
        Merger().RecordStart(feature.Id, new LocalMergeTarget(copy, "feature/x", "main", reviewed, reviewed));
        _sandbox.Must(copy, "checkout", "main");
        _sandbox.Must(copy, "merge", "--no-ff", "--no-edit", "feature/x");

        var outcome = Merger().Merge(feature.Id, confirmed: true, expectedCommit: reviewed);

        Assert.Equal(LocalMergeOutcomeKind.Merged, outcome.Kind);
        Assert.Equal(1, MergeCommitsOn(copy, "main"));
        Assert.Equal(LocalMergeStatus.Merged, _db.Features.Single(f => f.Id == feature.Id).LocalMergeStatus);
        Assert.Empty(Git.Writes);
    }
}
