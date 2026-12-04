using System.Net;
using DevCraft.Cli.Library;
using DevCraft.Cli.Menus;
using DevCraft.Core.Library;

namespace DevCraft.Cli.Tests.Beta12;

/// <summary>TEST-046: the two library imports from the CLI, and <c>devcraft merge</c> (TASK-068, TASK-069, R6.4 to R6.6).</summary>
// Reads DEVCRAFT_PROFILE_HOME, which ServiceFactory sets process-wide; share its collection so the value is stable.
[Collection("Service")]
public sealed class LibraryImportCliTests
{
    [Fact]
    public void ShowsAllCounters()
    {
        var api = new FakeApi().On("POST", "/api/library/import-v1", new
        {
            source = "folder:/x/.devcraft", profileFolder = "/x/.devcraft", added = 1, updated = 2, unchanged = 3, skipped = 4, locallyModified = 5, failed = 6,
            items = new object[]
            {
                new { kind = "skills", name = "Review", slug = "review", outcome = "LocallyModified", reason = "edited in DevCraft since the last import." },
                new { kind = "skills", name = "Gone", slug = "gone", outcome = "Failed", reason = "file skills/gone.md not found." },
            },
            errors = new[] { "Gone: file skills/gone.md not found.", "configure.json warning" },
        });
        var console = new FakeConsoleInteraction([]);
        console.EnqueueFieldEdit(new Dictionary<string, string> { ["folder"] = "/x/.devcraft" });

        new LibraryImportScreen(CliSessions.Create(api, console)).ImportFolder();

        Assert.Contains("Import finished: 1 added, 2 updated, 3 unchanged, 4 skipped, 5 locally modified, 6 failed.", console.StatusMessages);
        Assert.Contains("Source: folder:/x/.devcraft", console.StatusMessages);
        Assert.Contains("skills: Review - locally modified, kept: edited in DevCraft since the last import.", console.StatusMessages);
        Assert.Contains("skills: Gone - failed: file skills/gone.md not found.", console.StatusMessages);
        Assert.Contains("Error: configure.json warning", console.StatusMessages);
        Assert.DoesNotContain("Error: Gone: file skills/gone.md not found.", console.StatusMessages);
        Assert.Contains("\"folder\":\"/x/.devcraft\"", api.Sent("POST", "/api/library/import-v1").Single().Body);
    }

    [Fact]
    public void RepoCountersShownAsProvided()
    {
        var api = new FakeApi().On("POST", "/api/library/import-repo", new { source = "github.com/o/r", fromCatalog = true, added = 2, updated = 0, unchanged = 1, locallyModified = 0, failed = 0, items = Array.Empty<object>() });
        var console = new FakeConsoleInteraction(["https://github.com/o/r"]);

        new LibraryImportScreen(CliSessions.Create(api, console)).ImportUrl();

        Assert.Contains("Import finished: 2 added, 0 updated, 1 unchanged, 0 locally modified, 0 failed.", console.StatusMessages);
        Assert.Contains(LibraryImportScreen.UrlPrompt, console.AskPrompts);
    }

    [Fact]
    public void FolderPromptDefaultsToProfile()
    {
        var api = new FakeApi().On("POST", "/api/library/import-v1", new { profileFolder = "p", added = 0, failed = 0 });
        var console = new FakeConsoleInteraction([]);

        new LibraryImportScreen(CliSessions.Create(api, console)).ImportFolder();

        var field = Assert.Single(console.FieldEditFields.Single());
        Assert.Equal(V1LibraryImporter.DefaultProfileFolder(), field.InitialValue);
        // Keeping the default sends no body, so the service keeps today's behavior.
        Assert.Null(api.Sent("POST", "/api/library/import-v1").Single().Body);
    }

    [Fact]
    public void NonGitHubUrlShowsServiceMessage()
    {
        var api = new FakeApi().On("POST", "/api/library/import-repo", new { error = "Only GitHub repository URLs are supported (https://github.com/owner/repo)." }, HttpStatusCode.BadRequest);
        var console = new FakeConsoleInteraction(["https://gitlab.com/o/r"]);

        new LibraryImportScreen(CliSessions.Create(api, console)).ImportUrl();

        Assert.Contains(console.StatusMessages, m => m.Contains("GitHub", StringComparison.Ordinal));
    }

    [Fact]
    public void SettingsOpensTheSameImports()
    {
        var screens = new CliScreens();
        MainMenuSections.Wire(screens);
        var api = new FakeApi().On("POST", "/api/library/import-v1", new { added = 0 });
        var console = new FakeConsoleInteraction([]);

        screens.ImportLibraryFolder(CliSessions.Create(api, console));

        Assert.Single(api.Sent("POST", "/api/library/import-v1"));
        Assert.Contains(LibraryImportScreen.FolderTitle, console.FieldEditTitles);
    }

    [Fact]
    public void MergeCommandRedirects()
    {
        using var output = new StringWriter();

        var exit = MergeCommand.Run(output);

        Assert.Equal(0, exit);
        Assert.Equal("Import library content under Library > Import Existing Library", output.ToString().Trim());
    }

    [Fact]
    public void ProcessHostMergePrintsTheRedirect()
    {
        var original = Console.Out;
        using var output = new StringWriter();
        Console.SetOut(output);
        int exit;
        try
        {
            exit = new ProcessCliHost().RunMerge(["anything"]);
        }
        finally
        {
            Console.SetOut(original);
        }

        Assert.Equal(0, exit);
        Assert.Contains(MergeCommand.Message, output.ToString(), StringComparison.Ordinal);
    }
}
