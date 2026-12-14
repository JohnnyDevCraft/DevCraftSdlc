using DevCraft.Core.Automation;
using DevCraft.Core.Domain;
using DevCraft.Core.Git;
using DevCraft.Core.Tests.ManagerSync;

namespace DevCraft.Core.Tests.Git;

/// <summary>The shared refresher reads every copy of a Project and never throws (WI-151 R1, R4, TEST-017, TEST-018).</summary>
public sealed class ProjectRemoteRefresherTests
{
    [Fact]
    public void RefresherReadsCopiesInEveryGroup()
    {
        using var directory = new TestDirectory();
        using var db = directory.CreateContext();
        var project = new Project { Name = "App", RemoteRepoUrl = "" };
        var one = new RepoGroup { Name = "One", Path = directory.File("one") };
        var two = new RepoGroup { Name = "Two", Path = directory.File("two") };
        db.AddRange(project, one, two,
            new Repo { Project = project, RepoGroup = one, FolderName = "app" },
            new Repo { Project = project, RepoGroup = two, FolderName = "app-2" },
            new Repo { Project = project, RepoGroup = two, FolderName = "gone", Missing = true });
        db.SaveChanges();
        var git = new FakeLocalGit();
        git.Origins[Path.Combine(directory.File("one"), "app")] = OriginResult.Found("https://github.com/acme/app.git");
        git.Origins[Path.Combine(directory.File("two"), "app-2")] = OriginResult.Found("git@github.com:acme/app.git");

        var outcome = new ProjectRemoteRefresher(db, git).Refresh(project);
        db.SaveChanges();

        Assert.Equal(RemoteRefreshOutcomeKind.Fill, outcome.Kind);
        Assert.Equal(2, git.OriginReads.Count);
        Assert.DoesNotContain(git.OriginReads, p => p.EndsWith("gone", StringComparison.Ordinal));
        using var reread = directory.CreateContext();
        Assert.Equal("https://github.com/acme/app.git", reread.Projects.Single().RemoteRepoUrl);
    }

    [Fact]
    public void RefresherFailureNeverThrows()
    {
        using var directory = new TestDirectory();
        using var db = directory.CreateContext();
        var project = new Project { Name = "App", RemoteRepoUrl = "" };
        var group = new RepoGroup { Name = "One", Path = directory.File("one") };
        db.AddRange(project, group, new Repo { Project = project, RepoGroup = group, FolderName = "app" });
        db.SaveChanges();
        var git = new FakeLocalGit { OriginFailure = new InvalidOperationException("boom at https://user:hunter2@github.com/acme/app.git") };
        var log = new ManagerSyncCapturingLog();

        var outcome = new ProjectRemoteRefresher(db, git, log).Refresh(project);

        Assert.Equal(RemoteRefreshOutcomeKind.Keep, outcome.Kind);
        Assert.Equal("", project.RemoteRepoUrl);
        var line = Assert.Single(log.Entries);
        Assert.Contains("App", line.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("hunter2", log.AllText(), StringComparison.Ordinal);
    }

    [Fact]
    public void ReportableOutcomeIsLoggedMasked()
    {
        using var directory = new TestDirectory();
        using var db = directory.CreateContext();
        var project = new Project { Name = "App", RemoteRepoUrl = "https://github.com/acme/old.git" };
        var group = new RepoGroup { Name = "One", Path = directory.File("one") };
        db.AddRange(project, group, new Repo { Project = project, RepoGroup = group, FolderName = "app" });
        db.SaveChanges();
        var git = new FakeLocalGit();
        git.Origins[WorkingCopyAllocator.PathOf(db.Repos.Single())] = OriginResult.Found("https://user:hunter2@github.com/acme/new.git");
        var log = new ManagerSyncCapturingLog();

        var outcome = new ProjectRemoteRefresher(db, git, log).Refresh(project, "Work Item Init");

        Assert.Equal(RemoteRefreshOutcomeKind.Conflict, outcome.Kind);
        Assert.Equal("https://github.com/acme/old.git", project.RemoteRepoUrl);
        Assert.Contains("Work Item Init", Assert.Single(log.Entries).Message, StringComparison.Ordinal);
        Assert.DoesNotContain("hunter2", log.AllText(), StringComparison.Ordinal);
    }
}
