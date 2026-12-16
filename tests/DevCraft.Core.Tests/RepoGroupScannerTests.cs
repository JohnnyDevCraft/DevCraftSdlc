using DevCraft.Core.Domain;
using DevCraft.Core.Git;

namespace DevCraft.Core.Tests;

internal static class GitFixture
{
    /// <summary>A real repository (so Git itself reports its origin), with <paramref name="origin"/> as its origin when given.</summary>
    public static string Repo(string parent, string folder, string? origin)
    {
        var path = Path.Combine(parent, folder);
        Directory.CreateDirectory(path);
        Git(path, "init", "-q", "-b", "main");
        if (origin is not null)
        {
            Git(path, "remote", "add", "origin", origin);
        }

        return path;
    }

    public static void Git(string path, params string[] arguments)
    {
        var info = new System.Diagnostics.ProcessStartInfo("git") { WorkingDirectory = path, RedirectStandardOutput = true, RedirectStandardError = true };
        info.Environment["GIT_CONFIG_NOSYSTEM"] = "1";
        info.Environment["GIT_CONFIG_GLOBAL"] = Path.Combine(path, ".no-global-config");
        foreach (var argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        using var process = System.Diagnostics.Process.Start(info)!;
        var error = process.StandardError.ReadToEndAsync();
        process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"git {string.Join(' ', arguments)} failed: {error.Result}");
        }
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

    private static Task<RepoScanReport> Scan(Data.DevCraftDbContext db, RepoGroup group, Logging.IServiceActivityLog? log = null) =>
        new RepoGroupScanner(db, new Core.Git.LocalGit(), log).ScanAsync(group.Id);

    private static Project ExistingCopy(Data.DevCraftDbContext db, RepoGroup group, string folder, string stored)
    {
        var project = new Project { Name = folder, RemoteRepoUrl = stored };
        db.Projects.Add(project);
        db.Repos.Add(new Repo { Project = project, RepoGroup = group, FolderName = folder });
        db.SaveChanges();
        return project;
    }

    [Fact]
    public async Task RescanFillsBlankRemoteOfExistingCopy()
    {
        using var directory = new TestDirectory();
        using var db = directory.CreateContext();
        var (group, path) = Group(directory, db);
        GitFixture.Repo(path, "ShipSimV2", "https://github.com/JohnnyDevCraft/ShipSimV2.git");
        var project = ExistingCopy(db, group, "ShipSimV2", "");

        var report = await Scan(db, group);

        using var reread = directory.CreateContext();
        Assert.Equal("https://github.com/JohnnyDevCraft/ShipSimV2.git", reread.Projects.Single(p => p.Id == project.Id).RemoteRepoUrl);
        var update = Assert.Single(report.RemoteUpdates);
        Assert.Equal(("ShipSimV2", "Fill"), (update.Project, update.Kind));
        Assert.Empty(report.RemoteConflicts);
        Assert.Equal(1, report.Existing);
    }

    [Fact]
    public async Task RescanReportsConflictAndKeepsValue()
    {
        using var directory = new TestDirectory();
        using var db = directory.CreateContext();
        var (group, path) = Group(directory, db);
        GitFixture.Repo(path, "api", "https://github.com/acme/api-renamed.git");
        var project = ExistingCopy(db, group, "api", "https://github.com/acme/api.git");

        var report = await Scan(db, group);

        using var reread = directory.CreateContext();
        Assert.Equal("https://github.com/acme/api.git", reread.Projects.Single(p => p.Id == project.Id).RemoteRepoUrl);
        var conflict = Assert.Single(report.RemoteConflicts);
        Assert.Equal("Conflict", conflict.Kind);
        Assert.Contains("api-renamed", conflict.Note, StringComparison.Ordinal);
        Assert.Empty(report.RemoteUpdates);
    }

    [Fact]
    public async Task RescanNewProjectStoresNoCredentials()
    {
        using var directory = new TestDirectory();
        using var db = directory.CreateContext();
        var (group, path) = Group(directory, db);
        GitFixture.Repo(path, "secret", "https://user:hunter2token@github.com/acme/secret.git");
        var log = new ManagerSync.ManagerSyncCapturingLog();

        var report = await Scan(db, group, log);

        using var reread = directory.CreateContext();
        Assert.Equal("https://github.com/acme/secret.git", reread.Projects.Single().RemoteRepoUrl);
        Assert.DoesNotContain("hunter2token", System.Text.Json.JsonSerializer.Serialize(report), StringComparison.Ordinal);
        Assert.DoesNotContain("hunter2token", log.AllText(), StringComparison.Ordinal);
    }

    /// <summary>
    /// WI-151 review iteration 3, S1 (security L1, the store half): a new copy whose origin is not a repository address (set
    /// straight in <c>.git/config</c>, because <c>git remote add</c> refuses option-like values) creates a blank, local-only
    /// Project named after its folder, and the refusal is reported once as a conflict.
    /// </summary>
    [Theory]
    [InlineData("--upload-pack=touch /tmp/x")]
    [InlineData("-uhost:a/b")]
    public async Task RescanNewProjectNeverStoresAnOptionLikeOrigin(string origin)
    {
        using var directory = new TestDirectory();
        using var db = directory.CreateContext();
        var (group, path) = Group(directory, db);
        var copy = GitFixture.Repo(path, "dropped", origin: null);
        File.AppendAllText(Path.Combine(copy, ".git", "config"), $"[remote \"origin\"]\n\turl = {origin}\n");

        var report = await Scan(db, group);

        using var reread = directory.CreateContext();
        var project = reread.Projects.Single();
        Assert.Equal("", project.RemoteRepoUrl);
        Assert.Equal("dropped", project.Name);
        Assert.Equal(["dropped"], report.CreatedProjects);
        Assert.Equal(["dropped"], report.LocalOnlyRepos);
        var conflict = Assert.Single(report.RemoteConflicts);
        Assert.Equal("UnsafeOrigin", conflict.Kind);
        Assert.Empty(report.RemoteUpdates);

        // A second rescan keeps it blank and reports the refusal again, once.
        var again = await Scan(db, group);
        Assert.Equal("", directory.CreateContext().Projects.Single().RemoteRepoUrl);
        Assert.Single(again.RemoteConflicts);
    }

    [Fact]
    public async Task RescanContinuesWhenOneCopyFails()
    {
        using var directory = new TestDirectory();
        using var db = directory.CreateContext();
        var (group, path) = Group(directory, db);
        GitFixture.Repo(path, "a", "https://github.com/acme/a.git");
        var broken = GitFixture.Repo(path, "b", "https://github.com/acme/b.git");
        GitFixture.Repo(path, "c", "https://github.com/acme/c.git");
        File.WriteAllText(Path.Combine(broken, ".git", "config"), "[core\n\tbroken = = =\n[[[");
        var a = ExistingCopy(db, group, "a", "");
        var b = ExistingCopy(db, group, "b", "");
        var c = ExistingCopy(db, group, "c", "");

        var report = await Scan(db, group);

        using var reread = directory.CreateContext();
        Assert.Equal("https://github.com/acme/a.git", reread.Projects.Single(p => p.Id == a.Id).RemoteRepoUrl);
        Assert.Equal("", reread.Projects.Single(p => p.Id == b.Id).RemoteRepoUrl);
        Assert.Equal("https://github.com/acme/c.git", reread.Projects.Single(p => p.Id == c.Id).RemoteRepoUrl);
        Assert.Equal(2, report.RemoteUpdates.Count);
        Assert.Equal(3, report.Existing);
    }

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
