using System.Text.Json.Nodes;
using DevCraft.Cli.Navigation;
using DevCraft.Cli.RepoGroups;
using DevCraft.Core.Domain;

namespace DevCraft.Cli.Tests.Beta12;

/// <summary>TEST-030: Repo Group CRUD, the first scan on create and the full rescan report (R4.1, R4.4).</summary>
public sealed class RepoGroupsScreenTests
{
    private static readonly RepoGroup Work = new() { Name = "Work", Path = "/src/work", SortOrder = 1, ForPrs = false };

    private static object Scan(params (string Key, object Value)[] extra)
    {
        var scan = new JsonObject
        {
            ["groupId"] = Work.Id, ["path"] = "/src/work", ["added"] = 1, ["linked"] = 1, ["projectsCreated"] = 0, ["localOnly"] = 0,
            ["existing"] = 2, ["addedRepos"] = new JsonArray("api"), ["linkedRepos"] = new JsonArray("api"), ["createdProjects"] = new JsonArray(),
            ["localOnlyRepos"] = new JsonArray(), ["missing"] = new JsonArray(), ["skipped"] = new JsonArray(), ["notes"] = new JsonArray(),
        };
        foreach (var (key, value) in extra)
        {
            scan[key] = JsonNode.Parse(System.Text.Json.JsonSerializer.Serialize(value));
        }

        return scan;
    }

    private static FakeApi Api() => new FakeApi()
        .On("GET", "/api/repo-groups", new[] { Work })
        .On("POST", "/api/repo-groups", new { group = Work, scan = Scan() })
        .On("PUT", $"/api/repo-groups/{Work.Id}", Work)
        .On("DELETE", $"/api/repo-groups/{Work.Id}", new { ok = true });

    [Fact]
    public void CrudSendsAllFields()
    {
        var api = Api();
        var console = new FakeConsoleInteraction([], ["Edit", "Delete", "Yes"]);
        console.EnqueueNavigation(NavigationIntent.New);
        console.EnqueueFieldEdit(new Dictionary<string, string> { ["name"] = "Personal", ["path"] = "~/Source/mine", ["sortOrder"] = "2", ["forPrs"] = "yes" });
        console.EnqueueNavigation(NavigationIntent.Open, Work.Id.ToString());
        console.EnqueueFieldEdit(new Dictionary<string, string> { ["name"] = "Work 2", ["path"] = "/src/work2", ["sortOrder"] = "5", ["forPrs"] = "no" });
        console.EnqueueNavigation(NavigationIntent.Open, Work.Id.ToString());

        new RepoGroupsMenu(CliSessions.Create(api, console)).Run();

        var created = JsonNode.Parse(api.Sent("POST", "/api/repo-groups").Single().Body!)!;
        Assert.Equal("Personal", created["name"]!.GetValue<string>());
        Assert.Equal("~/Source/mine", created["path"]!.GetValue<string>());
        Assert.Equal(2, created["sortOrder"]!.GetValue<int>());
        Assert.True(created["forPrs"]!.GetValue<bool>());

        var edited = JsonNode.Parse(api.Sent("PUT", $"/api/repo-groups/{Work.Id}").Single().Body!)!;
        Assert.Equal("Work 2", edited["name"]!.GetValue<string>());
        Assert.Equal("/src/work2", edited["path"]!.GetValue<string>());
        Assert.Equal(5, edited["sortOrder"]!.GetValue<int>());
        Assert.False(edited["forPrs"]!.GetValue<bool>());
        Assert.Equal(["Name", "Path", "Sort order", "For pull requests (yes or no)"], console.FieldEditFields[1].Select(f => f.Label).ToArray());
        Assert.Equal(["Work", "/src/work", "1", "no"], console.FieldEditFields[1].Select(f => f.InitialValue).ToArray());

        Assert.Single(api.Sent("DELETE", $"/api/repo-groups/{Work.Id}"));
    }

    [Fact]
    public void CreateShowsFirstScan()
    {
        var api = Api();
        var console = new FakeConsoleInteraction([]);
        console.EnqueueNavigation(NavigationIntent.New);
        console.EnqueueFieldEdit(new Dictionary<string, string> { ["name"] = "Work", ["path"] = "/src/work", ["sortOrder"] = "1", ["forPrs"] = "no" });

        new RepoGroupsMenu(CliSessions.Create(api, console)).Run();

        Assert.Contains("Scan of /src/work: 1 added (1 linked, 0 new projects, 0 local only), 2 existing, 0 missing, 0 skipped.", console.StatusMessages);
        Assert.Contains("Added: api", console.StatusMessages);
    }

    [Fact]
    public void RescanShowsFullReport()
    {
        var api = Api().On("POST", $"/api/repo-groups/{Work.Id}/rescan", Scan(
            ("linkedRepos", new[] { "web" }),
            ("createdProjects", new[] { "tools" }),
            ("localOnlyRepos", new[] { "scratch" }),
            ("missing", new[] { "old" }),
            ("skipped", new[] { "docs" }),
            ("notes", new[] { "web: origin could not be read." }),
            ("dirtyCopies", new[] { "/src/work/web" })));
        var console = new FakeConsoleInteraction([], ["Rescan Repos"]);
        console.EnqueueNavigation(NavigationIntent.Open, Work.Id.ToString());

        new RepoGroupsMenu(CliSessions.Create(api, console)).Run();

        Assert.Single(api.Sent("POST", $"/api/repo-groups/{Work.Id}/rescan"));
        Assert.Contains("Linked to existing projects: web", console.StatusMessages);
        Assert.Contains("New projects: tools", console.StatusMessages);
        Assert.Contains("Local only (no origin): scratch", console.StatusMessages);
        Assert.Contains("Missing: old. The records are kept; remove them from Repositories if they are gone for good.", console.StatusMessages);
        Assert.Contains("Not git folders: docs", console.StatusMessages);
        Assert.Contains("web: origin could not be read.", console.StatusMessages);
        Assert.Contains("Dirty copies: /src/work/web", console.StatusMessages);
    }
}
