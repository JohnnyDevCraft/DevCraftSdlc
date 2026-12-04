using System.Net;
using System.Text.Json.Nodes;
using DevCraft.Cli.Library;
using DevCraft.Cli.Navigation;
using DevCraft.Core.Api.Contracts;

namespace DevCraft.Cli.Tests.Beta12;

/// <summary>TEST-041: the five library kinds from the CLI: list, view, search, create, edit, delete (TASK-063, R6.1, R6.2).</summary>
public sealed class LibraryScreenTests
{
    private static readonly Guid ItemId = Guid.NewGuid();

    private static FakeApi Service(string route) => new FakeApi()
        .On("GET", $"/api/library/{route}", new[] { new { id = ItemId, name = "Old name", content = "Old content", source = "bundled" } })
        .On("GET", $"/api/library/{route}/{ItemId}", new { id = ItemId, name = "Old name", content = "Old content" })
        .On("POST", $"/api/library/{route}", new { id = Guid.NewGuid(), name = "New", content = "c" })
        .On("PUT", $"/api/library/{route}/*", new { id = ItemId, name = "Renamed", content = "c" })
        .On("DELETE", $"/api/library/{route}/*", new { ok = true });

    private static LibraryKindScreen Screen(FakeApi api, FakeConsoleInteraction console, LibraryKind kind) =>
        new(CliSessions.Create(api, console), kind, new LibraryConversation(CliSessions.Create(api, console), new FakeInteractiveProcessRunner(), new FakeShellRunner((_, _) => new(0, "", ""))));

    [Theory]
    [InlineData(LibraryKind.Skills, "skills")]
    [InlineData(LibraryKind.Standards, "standards")]
    [InlineData(LibraryKind.Architectures, "architectures")]
    [InlineData(LibraryKind.Governance, "governance")]
    [InlineData(LibraryKind.Templates, "templates")]
    public void FiveKindsCrud(LibraryKind kind, string route)
    {
        var api = Service(route);
        var console = new FakeConsoleInteraction([], [LibraryKindScreen.View, LibraryKindScreen.Edit, LibraryKindScreen.Delete, "Yes"]);
        console.EnqueueNavigation(NavigationIntent.New);
        console.EnqueueFieldEdit(new Dictionary<string, string> { ["name"] = "New" });
        console.EnqueueTextEdit("# New content");
        console.EnqueueNavigation(NavigationIntent.Open, ItemId.ToString());
        console.EnqueueNavigation(NavigationIntent.Open, ItemId.ToString());
        console.EnqueueFieldEdit(new Dictionary<string, string> { ["name"] = "Renamed" });
        console.EnqueueTextEdit("# Edited content");
        console.EnqueueNavigation(NavigationIntent.Open, ItemId.ToString());

        Screen(api, console, kind).Show();

        Assert.Contains("Old name", console.NavigationOptions[0].Items.Single().Label);
        var created = JsonNode.Parse(api.Sent("POST", $"/api/library/{route}").Single().Body!)!;
        Assert.Equal("New", created["name"]!.GetValue<string>());
        Assert.Equal("# New content", created["content"]!.GetValue<string>());
        Assert.Contains("Old content", console.StatusMessages);
        var edited = JsonNode.Parse(api.Sent("PUT", $"/api/library/{route}/{ItemId}").Single().Body!)!;
        Assert.Equal("Renamed", edited["name"]!.GetValue<string>());
        Assert.Equal("# Edited content", edited["content"]!.GetValue<string>());
        Assert.Contains(console.FieldEditFields, fields => fields.Any(f => f.Key == "name" && f.InitialValue == "Old name"));
        Assert.Contains("Old content", console.TextEditInitialTexts);
        Assert.Single(api.Sent("DELETE", $"/api/library/{route}/{ItemId}"));
        Assert.Contains("Delete Old name?", console.SelectTitles);
    }

    [Fact]
    public void SearchFilters()
    {
        var api = new FakeApi().On("GET", "/api/library/standards", new[]
        {
            new { id = Guid.NewGuid(), name = "C# Standards", content = "Nullable enabled" },
            new { id = Guid.NewGuid(), name = "Angular", content = "Use signals" },
            new { id = Guid.NewGuid(), name = "Python", content = "Type hints, nullable checks" },
        });
        var console = new FakeConsoleInteraction([]);
        console.EnqueueNavigation(NavigationIntent.Filter);
        console.EnqueueFieldEdit(new Dictionary<string, string> { ["search"] = "NULLABLE" });

        Screen(api, console, LibraryKind.Standards).Show();

        Assert.Equal(3, console.NavigationOptions[0].Items.Count);
        Assert.Equal(["C# Standards", "Python"], console.NavigationOptions[1].Items.Select(i => i.Label).ToArray());
        Assert.Contains("NULLABLE", console.NavigationOptions[1].Title);
    }

    [Fact]
    public void DeleteInUseShowsRefusal()
    {
        var api = Service("skills")
            .On("DELETE", $"/api/library/skills/{ItemId}", new { error = "This Skill is in use and cannot be deleted." }, HttpStatusCode.Conflict);
        var console = new FakeConsoleInteraction([], [LibraryKindScreen.Delete, "Yes"]);
        console.EnqueueNavigation(NavigationIntent.Open, ItemId.ToString());

        Screen(api, console, LibraryKind.Skills).Show();

        Assert.Contains("This Skill is in use and cannot be deleted.", console.StatusMessages);
    }

    [Fact]
    public void ValidationErrorShown()
    {
        var api = Service("governance")
            .On("POST", "/api/library/governance", new { error = "name is required." }, HttpStatusCode.BadRequest);
        var console = new FakeConsoleInteraction([]);
        console.EnqueueNavigation(NavigationIntent.New);
        console.EnqueueFieldEdit(new Dictionary<string, string> { ["name"] = "" });
        console.EnqueueTextEdit("text");

        Screen(api, console, LibraryKind.Governance).Show();

        Assert.Contains("name is required.", console.StatusMessages);
    }

    [Fact]
    public void TemplatesSayTheyAreProjectTypes()
    {
        var console = new FakeConsoleInteraction([]);

        Screen(Service("templates"), console, LibraryKind.Templates).Show();

        Assert.Contains("Templates are project types", console.NavigationOptions[0].Notes![0]);
    }

    [Fact]
    public void MenuOffersFiveKindsAuthoringAndImports()
    {
        var console = new FakeConsoleInteraction([], ["Back"]);

        new LibraryMenu().Run(CliSessions.Create(new FakeApi(), console));

        Assert.Equal(
            ["Skills", "Standards", "Architectures", "Governance", "Templates", "Create Skill", "Create Standard", "Create Architecture", "Create Project Type",
             "Import Existing Library", "Import from URL", "Back"],
            console.SelectChoices[0].ToArray());
    }

    [Fact]
    public void OnlySkillsOfferRun()
    {
        var console = new FakeConsoleInteraction([], [LibraryKindScreen.Back]);
        console.EnqueueNavigation(NavigationIntent.Open, ItemId.ToString());

        Screen(Service("standards"), console, LibraryKind.Standards).Show();

        Assert.DoesNotContain(LibraryKindScreen.Run, console.SelectChoices[0]);
    }
}
