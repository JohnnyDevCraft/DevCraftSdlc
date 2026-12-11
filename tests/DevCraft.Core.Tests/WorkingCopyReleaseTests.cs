using DevCraft.Core.Automation;
using DevCraft.Core.Data;
using DevCraft.Core.Domain;

namespace DevCraft.Core.Tests;

/// <summary>Release working copy and Make safe and release (AFC-10b, AFC-10c).</summary>
public class WorkingCopyReleaseTests : IDisposable
{
    private readonly TestDirectory _dir = new();
    private readonly DevCraftDbContext _db;
    private readonly FakeGitInspector _git = new();
    private readonly Feature _feature;
    private readonly string _path = Path.Combine("/a", "p");

    public WorkingCopyReleaseTests()
    {
        _db = _dir.CreateContext();
        var (project, workItem, feature) = Seed.Feature(_db, FeatureStatus.Implementation, AutomationLevel.None);
        workItem.ExternalId = "PROJ-7";
        feature.Name = "CLI Logo";
        var group = new RepoGroup { Name = "A", Path = "/a" };
        _db.RepoGroups.Add(group);
        _db.SaveChanges();
        var repo = new Repo { ProjectId = project.Id, RepoGroupId = group.Id, FolderName = "p" };
        _db.Repos.Add(repo);
        _db.SaveChanges();
        feature.RepoId = repo.Id;
        _db.SaveChanges();
        _feature = feature;
    }

    private WorkingCopyRelease Release => new(_db, _git, "", new FakeClock());

    public void Dispose()
    {
        _db.Dispose();
        _dir.Dispose();
    }

    private void OnBranch(string branch, bool dirty = false)
    {
        _feature.Branch = branch;
        _db.SaveChanges();
        _git.Branches[_path] = branch;
        if (dirty)
        {
            _git.Dirty.Add(_path);
        }
    }

    [Fact]
    public void ReleaseCopy_NoBranch_ClearsRepoId()
    {
        Assert.True(Release.ReleaseCopy(_feature.Id).Ok);

        Assert.Null(_db.Features.Single().RepoId);
        Assert.Empty(_git.Commands);
    }

    [Fact]
    public void ReleaseCopy_RefusedWhileActive()
    {
        _feature.IsActive = true;
        _db.SaveChanges();

        Assert.False(Release.ReleaseCopy(_feature.Id).Ok);
        Assert.NotNull(_db.Features.Single().RepoId);
    }

    [Fact]
    public void ReleaseCopy_RefusedWhenBranchCheckedOut()
    {
        OnBranch("feature/logo");

        var result = Release.ReleaseCopy(_feature.Id);

        Assert.False(result.Ok);
        Assert.Contains("CLI Logo has branch feature/logo checked out in", result.Error);
        Assert.NotNull(_db.Features.Single().RepoId);
    }

    [Fact]
    public void ReleaseCopy_BranchButCopyBackOnCleanBase_Allowed()
    {
        _feature.Branch = "feature/logo";
        _db.SaveChanges();

        Assert.True(Release.ReleaseCopy(_feature.Id).Ok);
    }

    [Fact]
    public void ReleaseCopy_NoCopy_Refused()
    {
        _feature.RepoId = null;
        _db.SaveChanges();

        Assert.False(Release.ReleaseCopy(_feature.Id).Ok);
    }

    [Fact]
    public void MakeSafe_RunsCommandsInOrder()
    {
        OnBranch("feature/logo", dirty: true);

        var result = Release.MakeSafeAndRelease(_feature.Id);

        Assert.True(result.Ok, result.Error);
        Assert.Equal(
            ["add -A", "commit -m PROJ-7 CLI Logo: work in progress, released by DevCraft", "push -u origin feature/logo", "checkout main"],
            _git.Commands.Select(c => c.Command));
        Assert.Null(_db.Features.Single().RepoId);
    }

    [Fact]
    public void MakeSafe_SkipsCommitWhenClean()
    {
        OnBranch("feature/logo");

        Assert.True(Release.MakeSafeAndRelease(_feature.Id).Ok);

        Assert.Equal(["add -A", "push -u origin feature/logo", "checkout main"], _git.Commands.Select(c => c.Command));
    }

    [Fact]
    public void MakeSafe_StopsOnPushFailureAndKeepsCopy()
    {
        OnBranch("feature/logo", dirty: true);
        _git.FailCommand = "push";

        var result = Release.MakeSafeAndRelease(_feature.Id);

        Assert.False(result.Ok);
        Assert.Contains("git push failed", result.Error);
        Assert.DoesNotContain(_git.Commands, c => c.Command.StartsWith("checkout"));
        Assert.NotNull(_db.Features.Single().RepoId);
    }

    /// <summary>PR #16 review S2: a Git error reading the remotes is never "no remote"; nothing is committed, pushed or released.</summary>
    [Fact]
    public void MakeSafe_UnreadableRemotesRefusedAndKeepsCopy()
    {
        OnBranch("feature/logo", dirty: true);
        _git.UnreadableRemotes.Add(_path);

        var result = Release.MakeSafeAndRelease(_feature.Id);

        Assert.False(result.Ok);
        Assert.Contains("could not read the repository's remotes", result.Error);
        Assert.Empty(_git.Commands);
        Assert.NotNull(_db.Features.Single().RepoId);
    }

    [Fact]
    public void MakeSafe_RefusedOnBaseBranch()
    {
        OnBranch("main", dirty: true);

        Assert.False(Release.MakeSafeAndRelease(_feature.Id).Ok);
        Assert.Empty(_git.Commands);
    }

    [Fact]
    public void MakeSafe_RefusedWhenCopyIsOnAnotherBranch()
    {
        _feature.Branch = "feature/logo";
        _db.SaveChanges();
        _git.Branches[_path] = "someone/else";

        Assert.False(Release.MakeSafeAndRelease(_feature.Id).Ok);
        Assert.Empty(_git.Commands);
    }

    [Fact]
    public void MakeSafe_RefusedWhileActive()
    {
        OnBranch("feature/logo", dirty: true);
        _feature.IsActive = true;
        _db.SaveChanges();

        Assert.False(Release.MakeSafeAndRelease(_feature.Id).Ok);
        Assert.Empty(_git.Commands);
    }

    [Fact]
    public void MakeSafeAndRelease_PullFails_ReleasesFeatureAndQuarantinesCopy()
    {
        OnBranch("feature/logo", dirty: true);
        _git.ResetOutcomes[_path] = GitSyncOutcome.PullFailed;

        var result = Release.MakeSafeAndRelease(_feature.Id);

        Assert.True(result.Ok);
        Assert.Contains("pull", result.Warning);
        Assert.Null(_db.Features.Single().RepoId);
        var repo = _db.Repos.Single();
        Assert.Equal(RepoCleanupStatus.Failed, repo.CleanupStatus);
        Assert.Contains("pull", repo.CleanupError);
    }
}
