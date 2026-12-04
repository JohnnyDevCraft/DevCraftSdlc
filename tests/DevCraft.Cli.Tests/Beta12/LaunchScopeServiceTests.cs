using DevCraft.Cli.Scope;
using DevCraft.Core.Domain;

namespace DevCraft.Cli.Tests.Beta12;

public sealed class LaunchScopeServiceTests
{
    private static (FakeApi Api, Project First, Project Second, string Root) Ambiguous(string firstName = "First", string secondName = "Second")
    {
        var root = Path.Combine(Path.GetTempPath(), "devcraft-scope-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "app"));
        var first = new Project { Name = firstName };
        var second = new Project { Name = secondName };
        var a = new RepoGroup { Name = "A", Path = root };
        var b = new RepoGroup { Name = "B", Path = root + Path.DirectorySeparatorChar };
        var api = new FakeApi()
            .On("GET", "/api/repo-groups", new[] { a, b })
            .On("GET", "/api/repos", new[]
            {
                new Repo { ProjectId = first.Id, RepoGroupId = a.Id, FolderName = "app" },
                new Repo { ProjectId = second.Id, RepoGroupId = b.Id, FolderName = "app" },
            })
            .On("GET", "/api/projects", new[] { first, second });
        return (api, first, second, Path.Combine(root, "app"));
    }

    private static FakeGitRunner GitAt(string root) => new FakeGitRunner().On("rev-parse --show-toplevel", 0, root + Environment.NewLine);

    [Fact]
    public void AmbiguousOffersProjectsAndGlobal()
    {
        var (api, _, second, root) = Ambiguous();
        var console = new FakeConsoleInteraction([], ["Second"]);

        var scope = new LaunchScopeService(GitAt(root), api.Client, console).Resolve(root);

        Assert.True(scope.IsSuccess);
        Assert.Equal(second.Id, scope.Value!.ProjectId);
        Assert.Equal(["First", "Second", LaunchScopeService.GlobalChoice], console.SelectChoices.Single().ToArray());
    }

    [Fact]
    public void AmbiguousNeverAutoSelects()
    {
        var (api, _, _, root) = Ambiguous();
        var console = new FakeConsoleInteraction([], [LaunchScopeService.GlobalChoice]);

        var scope = new LaunchScopeService(GitAt(root), api.Client, console).Resolve(root);

        Assert.Single(console.SelectTitles);
        Assert.True(scope.Value!.IsGlobal);
        Assert.Equal("Scope: Global", scope.Value.Label);
    }

    [Fact]
    public void SameNamedCandidatesPickTheChosenProject()
    {
        var (api, first, second, root) = Ambiguous("API", "API");
        var console = new FakeConsoleInteraction([], [$"API ({second.Id.ToString()[..8]})"]);

        var scope = new LaunchScopeService(GitAt(root), api.Client, console).Resolve(root);

        Assert.Equal(second.Id, scope.Value!.ProjectId);
        Assert.Contains($"API ({first.Id.ToString()[..8]})", console.SelectChoices.Single());
    }

    [Fact]
    public void ProjectNamedLikeGlobalIsNotGlobal()
    {
        var (api, first, _, root) = Ambiguous(LaunchScopeService.GlobalChoice, "Second");
        var console = new FakeConsoleInteraction([], [$"{LaunchScopeService.GlobalChoice} ({first.Id.ToString()[..8]})"]);

        var scope = new LaunchScopeService(GitAt(root), api.Client, console).Resolve(root);

        Assert.Equal(first.Id, scope.Value!.ProjectId);
        Assert.Single(console.SelectChoices.Single(), LaunchScopeService.GlobalChoice);
    }

    [Fact]
    public void MissingGitFallsBackToGlobalWithStatus()
    {
        var api = new FakeApi();
        var console = new FakeConsoleInteraction([]);

        var scope = new LaunchScopeService(new ThrowingGitRunner(), api.Client, console).Resolve(Path.GetTempPath());

        Assert.True(scope.Value!.IsGlobal);
        Assert.Contains(console.StatusMessages, m => m.Contains("Git is not installed", StringComparison.Ordinal) && m.Contains("global scope", StringComparison.Ordinal));
        Assert.Empty(api.Requests);
    }

    [Fact]
    public void NotARepoIsGlobal()
    {
        var api = new FakeApi();
        var git = new FakeGitRunner().On("rev-parse --show-toplevel", 128, "", "fatal: not a git repository");

        var scope = new LaunchScopeService(git, api.Client, new FakeConsoleInteraction([])).Resolve(Path.GetTempPath());

        Assert.True(scope.Value!.IsGlobal);
        Assert.Empty(api.Requests);
    }

    [Fact]
    public void TrackedRootIsThatProject()
    {
        var root = Path.Combine(Path.GetTempPath(), "devcraft-scope-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "app"));
        var project = new Project { Name = "Tracked" };
        var group = new RepoGroup { Name = "G", Path = root };
        var api = new FakeApi()
            .On("GET", "/api/repo-groups", new[] { group })
            .On("GET", "/api/repos", new[] { new Repo { ProjectId = project.Id, RepoGroupId = group.Id, FolderName = "app" } })
            .On("GET", "/api/projects", new[] { project });

        var scope = new LaunchScopeService(GitAt(Path.Combine(root, "app")), api.Client, new FakeConsoleInteraction([])).Resolve(Path.Combine(root, "app", "src"));

        Assert.Equal(project.Id, scope.Value!.ProjectId);
        Assert.Equal("Scope: Tracked", scope.Value.Label);
    }
}
