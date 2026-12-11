using DevCraft.Core.Automation;
using DevCraft.Core.Domain;

namespace DevCraft.Core.Tests.LocalGit;

/// <summary>
/// TEST-085 (WI-143 R7.4, R10.8): a local-only copy on its feature branch is not refused as "unpushed": its commits stay
/// on that branch in the same repository, so recycling switches to the base and the branch is kept.
/// </summary>
public sealed class RepoAvailabilityTests : IDisposable
{
    private readonly GitSandbox _sandbox = new();
    private readonly TestDirectory _dir = new();

    public void Dispose()
    {
        _sandbox.Dispose();
        _dir.Dispose();
    }

    [Fact]
    public void LocalOnlyBranchCopyNotQuarantined()
    {
        using var db = _dir.CreateContext();
        var group = new RepoGroup { Name = "Local", Path = _sandbox.Root, SortOrder = 1 };
        var project = new Project { Name = "Solo", RemoteRepoUrl = "" };
        var repo = new Repo { Project = project, RepoGroup = group, FolderName = "solo" };
        var feature = new Feature { Name = "F", Status = FeatureStatus.Complete, Project = project, WorkItem = new WorkItem { Name = "W", Number = 1 }, Branch = "feature/x" };
        db.AddRange(repo, feature);
        db.SaveChanges();
        var copy = _sandbox.CreateLocalOnly("solo");
        _sandbox.Must(copy, "checkout", "-b", "feature/x");
        _sandbox.Commit(copy, "work.txt", "work\n", "Feature work");
        var tip = _sandbox.Head(copy);
        RepoCleanup.MarkPending(repo, feature.Id, DateTime.UtcNow);
        var report = new TickReport();

        var recycled = new RepoAvailability(db, new GitInspector(), "").Recycle(repo, report);

        Assert.True(recycled, string.Join(" | ", report.CleanupFailures.Select(f => f.Reason)));
        Assert.Equal("main", _sandbox.Branch(copy));
        Assert.Equal(tip, _sandbox.Must(copy, "rev-parse", "feature/x").Trim());
        Assert.Equal(RepoCleanupStatus.None, repo.CleanupStatus);
    }
}
