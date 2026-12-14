using System.Text.Json.Nodes;
using DevCraft.Cli.Navigation;
using DevCraft.Cli.Projects;
using DevCraft.Cli.Scope;
using DevCraft.Core.Domain;

namespace DevCraft.Cli.Tests.Beta12;

/// <summary>TEST-035: Projects CRUD, scope, the seven documents, read-change-write saves, links and the Version 1 import (R4.7 to R4.10).</summary>
public sealed class ProjectsScreenTests
{
    private static readonly Guid AlphaId = Guid.NewGuid();
    private static readonly Guid S1 = Guid.NewGuid();
    private static readonly Guid S2 = Guid.NewGuid();
    private static readonly Guid A1 = Guid.NewGuid();
    private static readonly Guid G1 = Guid.NewGuid();

    private static JsonObject AlphaJson() => new()
    {
        ["id"] = AlphaId, ["name"] = "Alpha", ["remoteRepoUrl"] = "https://example.invalid/alpha.git", ["description"] = "The alpha app.",
        ["architecture"] = "arch text", ["discovery"] = "discovery text", ["theme"] = "theme text", ["design"] = "design text",
        ["standards"] = "standards text", ["model"] = "model text", ["governance"] = "governance text", ["futureField"] = "keep me",
    };

    private static FakeApi Api() => new FakeApi()
        .On("GET", "/api/projects", new[] { AlphaJson() })
        .On("GET", $"/api/projects/{AlphaId}", AlphaJson())
        .On("POST", "/api/projects", AlphaJson())
        .On("PUT", $"/api/projects/{AlphaId}", AlphaJson())
        .On("DELETE", $"/api/projects/{AlphaId}", new { ok = true });

    private static ProjectsMenu Menu(FakeApi api, FakeConsoleInteraction console, LaunchScope? scope = null) =>
        new(CliSessions.Create(api, console, scope), ProjectFlowsFactory.None);

    private static JsonNode Put(FakeApi api, int index = 0) => JsonNode.Parse(api.Sent("PUT", $"/api/projects/{AlphaId}").ElementAt(index).Body!)!;

    [Fact]
    public void CrudFields()
    {
        var api = Api();
        var console = new FakeConsoleInteraction([], [ProjectsMenu.Edit, ProjectsMenu.Delete, "Yes"]);
        console.EnqueueNavigation(NavigationIntent.New);
        console.EnqueueFieldEdit(new Dictionary<string, string> { ["name"] = "Beta", ["remoteRepoUrl"] = "https://example.invalid/beta.git", ["description"] = "Beta app." });
        console.EnqueueNavigation(NavigationIntent.Open, AlphaId.ToString());
        console.EnqueueFieldEdit(new Dictionary<string, string> { ["name"] = "Alpha 2", ["remoteRepoUrl"] = "https://example.invalid/alpha2.git", ["description"] = "Changed." });
        console.EnqueueNavigation(NavigationIntent.Open, AlphaId.ToString());

        Menu(api, console).Run();

        var created = JsonNode.Parse(api.Sent("POST", "/api/projects").Single().Body!)!;
        Assert.Equal("Beta", created["name"]!.GetValue<string>());
        Assert.Equal("https://example.invalid/beta.git", created["remoteRepoUrl"]!.GetValue<string>());
        Assert.Equal("Beta app.", created["description"]!.GetValue<string>());

        Assert.Equal(["Name", "Remote URL", "Description"], console.FieldEditFields[0].Select(f => f.Label).ToArray());
        // Edit also shows "Sync without a remote" (WI-151 TASK-076); it is left unchanged here, so only the generic save runs.
        Assert.Equal(["name", "remoteRepoUrl", "description", "syncWithoutRemote"], console.FieldEditFields[1].Select(f => f.Key).ToArray());
        Assert.Equal(["Alpha", "https://example.invalid/alpha.git", "The alpha app.", "no"], console.FieldEditFields[1].Select(f => f.InitialValue).ToArray());
        Assert.Empty(api.Sent("PUT", $"/api/projects/{AlphaId}/sync-without-remote"));
        var edited = Put(api);
        Assert.Equal("Alpha 2", edited["name"]!.GetValue<string>());
        Assert.Equal("https://example.invalid/alpha2.git", edited["remoteRepoUrl"]!.GetValue<string>());
        Assert.Equal("Changed.", edited["description"]!.GetValue<string>());
        Assert.Equal("arch text", edited["architecture"]!.GetValue<string>());

        Assert.Single(api.Sent("DELETE", $"/api/projects/{AlphaId}"));
    }

    [Fact]
    public void ScopedShowsOnlyProject()
    {
        var api = Api();
        var console = new FakeConsoleInteraction([], [ProjectsMenu.Back]);

        Menu(api, console, new LaunchScope(AlphaId, "Alpha")).Run();

        Assert.Empty(console.NavigationOptions);
        Assert.DoesNotContain(api.Requests, r => r.Method == "GET" && r.Path == "/api/projects");
        Assert.Equal("Alpha", console.SelectTitles[0]);
        Assert.Contains("Remote URL: https://example.invalid/alpha.git", console.StatusMessages);
    }

    [Fact]
    public void SevenDocumentsEditable()
    {
        var api = Api();
        List<string> selections = [ProjectsMenu.Documents];
        foreach (var field in ProjectFields.Documents)
        {
            selections.AddRange([field.Label, ProjectDocumentsScreen.Edit]);
        }

        selections.Add(ProjectDocumentsScreen.Back);
        var console = new FakeConsoleInteraction([], selections);
        foreach (var field in ProjectFields.Documents)
        {
            console.EnqueueTextEdit($"new {field.Key}");
        }

        console.EnqueueNavigation(NavigationIntent.Open, AlphaId.ToString());

        Menu(api, console).Run();

        Assert.Equal(["Architecture", "Discovery", "Theme", "Design", "Standards", "Model", "Governance", "Back"], console.SelectChoices[1].ToArray());
        Assert.Equal(7, api.Sent("PUT", $"/api/projects/{AlphaId}").Count());
        for (int i = 0; i < 7; i++)
        {
            var field = ProjectFields.Documents[i];
            Assert.Equal($"new {field.Key}", Put(api, i)[field.Key]!.GetValue<string>());
            Assert.Equal($"{field.Key} text".Replace("architecture", "arch"), console.TextEditInitialTexts[i]);
        }
    }

    [Fact]
    public void SaveChangesOnlyEditedField()
    {
        var api = Api();
        var console = new FakeConsoleInteraction([], [ProjectsMenu.Documents, "Discovery", ProjectDocumentsScreen.Edit, ProjectDocumentsScreen.Back]);
        console.EnqueueTextEdit("discovery v2");
        console.EnqueueNavigation(NavigationIntent.Open, AlphaId.ToString());
        int getsBeforeEdit = -1;
        console.OnSelect = (title, answer) =>
        {
            if (answer == ProjectDocumentsScreen.Edit)
            {
                getsBeforeEdit = api.Sent("GET", $"/api/projects/{AlphaId}").Count();
            }
        };

        Menu(api, console).Run();

        var saved = Put(api);
        Assert.Equal("discovery v2", saved["discovery"]!.GetValue<string>());
        foreach (var other in new[] { "architecture", "theme", "design", "standards", "model", "governance" })
        {
            Assert.Equal(AlphaJson()[other]!.GetValue<string>(), saved[other]!.GetValue<string>());
        }

        Assert.Equal("keep me", saved["futureField"]!.GetValue<string>());
        Assert.Equal("Alpha", saved["name"]!.GetValue<string>());
        // Read-change-write: a fresh GET right before the save.
        Assert.True(api.Sent("GET", $"/api/projects/{AlphaId}").Count() > getsBeforeEdit);
    }

    [Fact]
    public void LinksWholeListReplace()
    {
        var api = Api()
            .On("GET", $"/api/projects/{AlphaId}/links", new { standardIds = new[] { S1 }, architectureIds = new[] { A1 }, governanceIds = new[] { G1 } })
            .On("PUT", $"/api/projects/{AlphaId}/links", new { ok = true })
            .On("GET", "/api/library/standards", new[] { new Standard { Id = S1, Name = "C# rules" }, new Standard { Id = S2, Name = "API rules" } });
        var console = new FakeConsoleInteraction([], [ProjectsMenu.Links, ProjectLinksScreen.Standards, ProjectLinksScreen.Add, ProjectLinksScreen.Back, ProjectLinksScreen.Back]);
        console.EnqueueSelectMany("API rules");
        console.EnqueueNavigation(NavigationIntent.Open, AlphaId.ToString());

        Menu(api, console).Run();

        Assert.Equal(["API rules"], console.SelectManyChoices[0].ToArray());
        var body = JsonNode.Parse(api.Sent("PUT", $"/api/projects/{AlphaId}/links").Single().Body!)!;
        Assert.Equal([S1, S2], body["standardIds"]!.AsArray().Select(n => n!.GetValue<Guid>()).ToArray());
        Assert.Equal([A1], body["architectureIds"]!.AsArray().Select(n => n!.GetValue<Guid>()).ToArray());
        Assert.Equal([G1], body["governanceIds"]!.AsArray().Select(n => n!.GetValue<Guid>()).ToArray());
    }

    [Fact]
    public void ImportV1ShowsNineCounters()
    {
        var api = Api().On("POST", "/api/projects/import-v1", new
        {
            profileFolder = "/Users/me/.DevCraft", projectsAdded = 1, groupsAdded = 2, reposAdded = 3, featuresAdded = 4, featuresSkipped = 5,
            workItemsAdded = 6, documentsAdded = 7, attachmentsAdded = 8, binaryFilesSkipped = 9,
            notes = new[] { "Feature X had no folder." }, errors = new[] { "projects.json line 3 could not be read." },
        });
        var console = new FakeConsoleInteraction([], [ProjectsSection.ImportV1, ProjectsSection.Back]);

        new ProjectsSection(ProjectFlowsFactory.None).Run(CliSessions.Create(api, console));

        Assert.Single(api.Sent("POST", "/api/projects/import-v1"));
        foreach (var counter in new[]
                 {
                     "Projects added: 1", "Repo Groups added: 2", "Repositories added: 3", "Features added: 4", "Features skipped: 5",
                     "Work Items added: 6", "Documents added: 7", "Attachments added: 8", "Binary files skipped: 9",
                 })
        {
            Assert.Contains(counter, console.StatusMessages);
        }

        Assert.Contains("Note: Feature X had no folder.", console.StatusMessages);
        Assert.Contains("Error: projects.json line 3 could not be read.", console.StatusMessages);
    }
}
