using DevCraft.Core.Domain;
using DevCraft.Core.Git;

namespace DevCraft.Core.Tests;

internal static class GitFixture
{
    public static string Repo(string parent, string folder, string? origin)
    {
        var path = Path.Combine(parent, folder);
        Directory.CreateDirectory(Path.Combine(path, ".git"));
        var config = "[core]\n\trepositoryformatversion = 0\n\tbare = false\n";
        if (origin is not null)
        {
            config += $"[remote \"origin\"]\n\turl = {origin}\n\tfetch = +refs/heads/*:refs/remotes/origin/*\n";
        }

        File.WriteAllText(Path.Combine(path, ".git", "config"), config + "[branch \"main\"]\n\tremote = origin\n");
        return path;
    }
}

public class GitConfigOriginReaderTests
{
    [Fact]
    public async Task Reads_OriginUrl()
    {
        using var directory = new TestDirectory();
        var repo = GitFixture.Repo(directory.Path, "api", "git@github.com:acme/api.git");
        var shell = new FakeShellRunner();

        Assert.Equal("git@github.com:acme/api.git", await new GitConfigOriginReader(shell).ReadAsync(repo));
        Assert.Empty(shell.Calls);
    }

    [Fact]
    public async Task Worktree_FollowsGitdirAndCommondir()
    {
        using var directory = new TestDirectory();
        var main = GitFixture.Repo(directory.Path, "main", "https://github.com/acme/api.git");
        var worktreeGitDir = Path.Combine(main, ".git", "worktrees", "feature");
        Directory.CreateDirectory(worktreeGitDir);
        File.WriteAllText(Path.Combine(worktreeGitDir, "commondir"), "../..\n");
        var worktree = Path.Combine(directory.Path, "feature");
        Directory.CreateDirectory(worktree);
        File.WriteAllText(Path.Combine(worktree, ".git"), $"gitdir: {worktreeGitDir}\n");

        Assert.Equal("https://github.com/acme/api.git", await new GitConfigOriginReader(new FakeShellRunner()).ReadAsync(worktree));
    }

    [Fact]
    public async Task NoOrigin_ReturnsNull()
    {
        using var directory = new TestDirectory();
        var repo = GitFixture.Repo(directory.Path, "local", null);
        var shell = new FakeShellRunner();

        Assert.Null(await new GitConfigOriginReader(shell).ReadAsync(repo));
        Assert.Empty(shell.Calls);
    }

    [Fact]
    public async Task Malformed_FallsBackToShell()
    {
        using var directory = new TestDirectory();
        var repo = Path.Combine(directory.Path, "odd");
        Directory.CreateDirectory(repo);
        File.WriteAllText(Path.Combine(repo, ".git"), "garbage");
        var shell = new FakeShellRunner();
        shell.Enqueue(0, "https://github.com/acme/odd.git\n");

        Assert.Equal("https://github.com/acme/odd.git", await new GitConfigOriginReader(shell).ReadAsync(repo));
        Assert.Contains("remote get-url origin", Assert.Single(shell.Calls).Command);
    }
}

public class RepoGroupScannerTests
{
    private static (RepoGroup Group, string Path) Group(TestDirectory directory, Data.DevCraftDbContext db)
    {
        var path = directory.File("group");
        Directory.CreateDirectory(path);
        var group = new RepoGroup { Name = "Main", Path = path };
        db.RepoGroups.Add(group);
        db.SaveChanges();
        return (group, path);
    }

    private static Task<RepoScanReport> Scan(Data.DevCraftDbContext db, RepoGroup group) =>
        new RepoGroupScanner(db, new GitConfigOriginReader(new FakeShellRunner())).ScanAsync(group.Id);

    [Fact]
    public async Task Scan_ImmediateChildrenOnly_IgnoresNested_AndNonGitFolders()
    {
        using var directory = new TestDirectory();
        using var db = directory.CreateContext();
        var (group, path) = Group(directory, db);
        GitFixture.Repo(path, "api", "https://github.com/acme/api.git");
        GitFixture.Repo(Path.Combine(path, "nested", "deeper"), "inner", "https://github.com/acme/inner.git");
        Directory.CreateDirectory(Path.Combine(path, "docs"));

        var report = await Scan(db, group);

        Assert.Equal(["api"], db.Repos.Select(r => r.FolderName));
        Assert.Equal(["docs", "nested"], report.Skipped.Order());
    }

    [Fact]
    public async Task Scan_LinksExistingProjectBySshVsHttpsOrigin()
    {
        using var directory = new TestDirectory();
        using var db = directory.CreateContext();
        var project = new Project { Name = "API", RemoteRepoUrl = "https://github.com/Acme/API.git" };
        db.Projects.Add(project);
        db.SaveChanges();
        var (group, path) = Group(directory, db);
        GitFixture.Repo(path, "api-copy", "git@github.com:acme/api.git");

        var report = await Scan(db, group);

        var repo = db.Repos.Single();
        Assert.Equal(project.Id, repo.ProjectId);
        Assert.Equal(group.Id, repo.RepoGroupId);
        Assert.Equal(1, report.Added);
        Assert.Equal(1, report.Linked);
        Assert.Equal(0, report.ProjectsCreated);
    }

    [Fact]
    public async Task Scan_CreatesProjectWhenNoMatch()
    {
        using var directory = new TestDirectory();
        using var db = directory.CreateContext();
        var (group, path) = Group(directory, db);
        GitFixture.Repo(path, "web", "https://github.com/acme/WebApp.git");

        var report = await Scan(db, group);

        var project = db.Projects.Single();
        Assert.Equal(("WebApp", "https://github.com/acme/WebApp.git"), (project.Name, project.RemoteRepoUrl));
        Assert.Equal(1, report.ProjectsCreated);
    }

    [Fact]
    public async Task Scan_NoOrigin_CreatesLocalOnlyProject()
    {
        using var directory = new TestDirectory();
        using var db = directory.CreateContext();
        var (group, path) = Group(directory, db);
        GitFixture.Repo(path, "scratch", null);

        var report = await Scan(db, group);

        var project = db.Projects.Single();
        Assert.Equal(("scratch", ""), (project.Name, project.RemoteRepoUrl));
        Assert.Equal(1, report.LocalOnly);
    }

    [Fact]
    public async Task Scan_Twice_IsIdempotent()
    {
        using var directory = new TestDirectory();
        using var db = directory.CreateContext();
        var (group, path) = Group(directory, db);
        GitFixture.Repo(path, "api", "https://github.com/acme/api.git");
        GitFixture.Repo(path, "scratch", null);
        await Scan(db, group);

        var second = await Scan(db, group);

        Assert.Equal(2, db.Repos.Count());
        Assert.Equal(2, db.Projects.Count());
        Assert.Equal((0, 0, 2), (second.Added, second.ProjectsCreated, second.Existing));
    }

    [Fact]
    public async Task Rescan_FolderDeleted_MarksMissingKeepsRecord_AndRestoredClearsIt()
    {
        using var directory = new TestDirectory();
        using var db = directory.CreateContext();
        var (group, path) = Group(directory, db);
        var repoPath = GitFixture.Repo(path, "api", "https://github.com/acme/api.git");
        await Scan(db, group);
        Directory.Delete(repoPath, recursive: true);

        var missing = await Scan(db, group);

        Assert.True(db.Repos.Single().Missing);
        Assert.Equal(["api"], missing.Missing);

        GitFixture.Repo(path, "api", "https://github.com/acme/api.git");
        await Scan(db, group);

        Assert.False(db.Repos.Single().Missing);
    }

    [Fact]
    public async Task Scan_DuplicateProjectUrls_PicksFirstAndReports()
    {
        using var directory = new TestDirectory();
        using var db = directory.CreateContext();
        var first = new Project { Name = "API one", RemoteRepoUrl = "https://github.com/acme/api" };
        db.Projects.Add(first);
        db.SaveChanges();
        db.Projects.Add(new Project { Name = "API two", RemoteRepoUrl = "git@github.com:acme/api.git" });
        db.SaveChanges();
        var (group, path) = Group(directory, db);
        GitFixture.Repo(path, "api", "https://github.com/acme/api.git");

        var report = await Scan(db, group);

        Assert.Contains(report.Notes, n => n.Contains("API one") && n.Contains("API two"));
        Assert.Single(db.Repos);
    }
}
