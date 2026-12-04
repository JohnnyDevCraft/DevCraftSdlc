using DevCraft.Core.Domain;
using DevCraft.Core.Scope;

namespace DevCraft.Core.Tests;

/// <summary>Launch-directory scope resolution (Beta 12 R1.3, R1.4, TEST-006).</summary>
public sealed class ScopeResolverTests : IDisposable
{
    private readonly GitSandbox _git = new();
    private readonly List<Project> _projects = [];
    private readonly List<RepoGroup> _groups = [];
    private readonly List<Repo> _repos = [];

    private (Project Project, Repo Repo) Track(string groupPath, string folder, Project? project = null, RepoGroup? group = null)
    {
        project ??= new Project { Name = "P-" + folder };
        if (!_projects.Contains(project))
        {
            _projects.Add(project);
        }

        group ??= _groups.FirstOrDefault(g => g.Path == groupPath) ?? new RepoGroup { Name = "G" + _groups.Count, Path = groupPath };
        if (!_groups.Contains(group))
        {
            _groups.Add(group);
        }

        var repo = new Repo { ProjectId = project.Id, RepoGroupId = group.Id, FolderName = folder };
        _repos.Add(repo);
        return (project, repo);
    }

    private ScopeResolution Resolve(string? root) => ScopeResolver.Resolve(root, _groups, _repos, _projects);

    private string ShowTopLevel(string directory) => _git.Must(directory, "rev-parse", "--show-toplevel").Trim();

    [Fact]
    public void NestedFolderResolvesToRoot()
    {
        var repo = _git.CreateLocalOnly("app");
        var nested = Directory.CreateDirectory(Path.Combine(repo, "src", "deep")).FullName;
        var (project, _) = Track(_git.Root, "app");

        var resolution = Resolve(ShowTopLevel(nested));

        Assert.Equal(ScopeKind.One, resolution.Kind);
        Assert.Equal(project.Id, resolution.Project!.ProjectId);
    }

    [Fact]
    public void LinkedWorktreeUsesOwnRoot()
    {
        var main = _git.CreateLocalOnly("main-copy");
        var worktree = Path.Combine(_git.Root, "wt-copy");
        _git.Must(main, "worktree", "add", "-b", "wt", worktree);
        var (mainProject, _) = Track(_git.Root, "main-copy");
        var (wtProject, _) = Track(_git.Root, "wt-copy", new Project { Name = "Worktree" });

        var resolution = Resolve(ShowTopLevel(worktree));

        Assert.Equal(ScopeKind.One, resolution.Kind);
        Assert.Equal(wtProject.Id, resolution.Project!.ProjectId);
        Assert.NotEqual(mainProject.Id, resolution.Project.ProjectId);
    }

    [Fact]
    public void SymlinkedParentMatches()
    {
        var real = Directory.CreateDirectory(Path.Combine(_git.Root, "real-parent")).FullName;
        Directory.CreateDirectory(Path.Combine(real, "app"));
        var link = Path.Combine(_git.Root, "link-parent");
        try
        {
            Directory.CreateSymbolicLink(link, real);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            return; // symlinks cannot be created here (for example Windows without developer mode)
        }

        var (project, _) = Track(link, "app");

        Assert.Equal(ScopeKind.One, Resolve(Path.Combine(real, "app")).Kind);
        Assert.Equal(project.Id, Resolve(Path.Combine(link, "app")).Project!.ProjectId);
    }

    [Fact]
    public void TildeGroupPathMatches()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var (project, _) = Track(Path.Combine("~", "devcraft-scope-test"), "app");

        var resolution = Resolve(Path.Combine(home, "devcraft-scope-test", "app"));

        Assert.Equal(ScopeKind.One, resolution.Kind);
        Assert.Equal(project.Id, resolution.Project!.ProjectId);
    }

    [Fact]
    public void CaseDifferenceIgnoredExceptLinux()
    {
        var (_, _) = Track(Path.Combine(_git.Root, "Group"), "App");

        var resolution = ScopeResolver.Resolve(Path.Combine(_git.Root, "group", "app"), _groups, _repos, _projects, ignoreCase: true);
        var strict = ScopeResolver.Resolve(Path.Combine(_git.Root, "group", "app"), _groups, _repos, _projects, ignoreCase: false);

        Assert.Equal(ScopeKind.One, resolution.Kind);
        Assert.Equal(ScopeKind.None, strict.Kind);
        Assert.Equal(!OperatingSystem.IsLinux(), PathCanonicalizer.IgnoreCase);
    }

    [Fact]
    public void UntrackedRepoIsGlobal()
    {
        var repo = _git.CreateLocalOnly("untracked");
        Track(_git.Root, "other");

        Assert.Equal(ScopeKind.None, Resolve(ShowTopLevel(repo)).Kind);
    }

    [Fact]
    public void OutsideRepoIsGlobal()
    {
        Track(_git.Root, "app");

        Assert.Equal(ScopeKind.None, Resolve(null).Kind);
    }

    [Fact]
    public void TwoGroupsSameFolderIsMany()
    {
        var parent = Directory.CreateDirectory(Path.Combine(_git.Root, "shared")).FullName;
        Track(parent, "app", new Project { Name = "First" }, new RepoGroup { Name = "A", Path = parent });
        Track(parent + Path.DirectorySeparatorChar, "app", new Project { Name = "Second" }, new RepoGroup { Name = "B", Path = parent + Path.DirectorySeparatorChar });

        var resolution = Resolve(Path.Combine(parent, "app"));

        Assert.Equal(ScopeKind.Many, resolution.Kind);
        Assert.Equal(["First", "Second"], resolution.Candidates.Select(c => c.ProjectName).Order().ToArray());
    }

    [Fact]
    public void SameProjectTwoReposIsOne()
    {
        var parent = Directory.CreateDirectory(Path.Combine(_git.Root, "same")).FullName;
        var project = new Project { Name = "Shared" };
        Track(parent, "app", project, new RepoGroup { Name = "A", Path = parent });
        Track(parent, "app", project, new RepoGroup { Name = "B", Path = parent });

        var resolution = Resolve(Path.Combine(parent, "app"));

        Assert.Equal(ScopeKind.One, resolution.Kind);
        Assert.Equal(project.Id, resolution.Project!.ProjectId);
    }

    [Fact]
    public void UngroupedRepoNeverMatches()
    {
        var project = new Project { Name = "Loose" };
        _projects.Add(project);
        _repos.Add(new Repo { ProjectId = project.Id, RepoGroupId = null, FolderName = "app" });

        Assert.Equal(ScopeKind.None, Resolve(Path.Combine(_git.Root, "app")).Kind);
    }

    [Fact]
    public void WindowsForwardSlashesNormalized()
    {
        var (project, _) = Track(_git.Root, "app");
        var forward = Path.Combine(_git.Root, "app").Replace('\\', '/');

        var resolution = Resolve(forward);

        Assert.Equal(ScopeKind.One, resolution.Kind);
        Assert.Equal(project.Id, resolution.Project!.ProjectId);
    }

    public void Dispose() => _git.Dispose();
}
