using System.Text.Json.Nodes;
using DevCraft.Cli.Navigation;
using DevCraft.Cli.RepoGroups;
using DevCraft.Core.Domain;

namespace DevCraft.Cli.Tests.Beta12;

/// <summary>TEST-031: repositories list, add, edit and remove; Remove Working Copy deletes the record only (R4.2, C2).</summary>
public sealed class ReposScreenTests
{
    private static readonly Project Alpha = new() { Name = "Alpha", RemoteRepoUrl = "https://example.invalid/alpha.git" };
    private static readonly Project Beta = new() { Name = "Beta" };

    private static FakeApi Api(RepoGroup group, Repo repo) => new FakeApi()
        .On("GET", "/api/repos", new[] { repo })
        .On("GET", "/api/projects", new[] { Alpha, Beta })
        .On("GET", "/api/repo-groups", new[] { group })
        .On("POST", "/api/repos", repo)
        .On("PUT", $"/api/repos/{repo.Id}", repo)
        .On("DELETE", $"/api/repos/{repo.Id}", new { ok = true });

    [Fact]
    public void AddEditRemove()
    {
        var group = new RepoGroup { Name = "Work", Path = "/src/work" };
        var repo = new Repo { FolderName = "api", ProjectId = Alpha.Id, RepoGroupId = group.Id };
        var api = Api(group, repo);
        var console = new FakeConsoleInteraction([], ["Alpha", "Work", "Edit", "Beta", "(none)", "Remove Working Copy", "Yes"]);
        console.EnqueueNavigation(NavigationIntent.New);
        console.EnqueueFieldEdit(new Dictionary<string, string> { ["folderName"] = "web" });
        console.EnqueueNavigation(NavigationIntent.Open, repo.Id.ToString());
        console.EnqueueFieldEdit(new Dictionary<string, string> { ["folderName"] = "api2" });
        console.EnqueueNavigation(NavigationIntent.Open, repo.Id.ToString());

        new ReposScreen(CliSessions.Create(api, console)).Run();

        var added = JsonNode.Parse(api.Sent("POST", "/api/repos").Single().Body!)!;
        Assert.Equal("web", added["folderName"]!.GetValue<string>());
        Assert.Equal(Alpha.Id, added["projectId"]!.GetValue<Guid>());
        Assert.Equal(group.Id, added["repoGroupId"]!.GetValue<Guid>());

        var edited = JsonNode.Parse(api.Sent("PUT", $"/api/repos/{repo.Id}").Single().Body!)!;
        Assert.Equal("api2", edited["folderName"]!.GetValue<string>());
        Assert.Equal(Beta.Id, edited["projectId"]!.GetValue<Guid>());
        Assert.Null(edited["repoGroupId"]);
        Assert.Equal("api", console.FieldEditFields[1].Single().InitialValue);
        // Editing offers the current project and group first.
        Assert.Equal("Alpha", console.SelectChoices[3][0]);
        Assert.Equal("Work", console.SelectChoices[4][0]);

        Assert.Single(api.Sent("DELETE", $"/api/repos/{repo.Id}"));
    }

    [Fact]
    public void RemoveWorkingCopyMapsToRepoDelete()
    {
        var root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "devcraft-repos-" + Guid.NewGuid().ToString("N"))).FullName;
        var copy = Directory.CreateDirectory(Path.Combine(root, "api")).FullName;
        File.WriteAllText(Path.Combine(copy, "README.md"), "keep me");
        try
        {
            var group = new RepoGroup { Name = "Work", Path = root };
            var repo = new Repo { FolderName = "api", ProjectId = Alpha.Id, RepoGroupId = group.Id };
            var api = Api(group, repo);
            var console = new FakeConsoleInteraction([], ["Remove Working Copy", "Yes"]);
            console.EnqueueNavigation(NavigationIntent.Open, repo.Id.ToString());

            new ReposScreen(CliSessions.Create(api, console)).Run();

            Assert.Contains("Remove Working Copy", console.SelectChoices[0]);
            Assert.Single(api.Sent("DELETE", $"/api/repos/{repo.Id}"));
            Assert.Contains(console.SelectTitles, t => t.Contains("The folder on disk is not deleted", StringComparison.Ordinal));
            Assert.True(File.Exists(Path.Combine(copy, "README.md")));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
