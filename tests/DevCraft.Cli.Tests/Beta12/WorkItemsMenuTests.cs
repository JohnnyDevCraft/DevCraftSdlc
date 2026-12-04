using System.Text.RegularExpressions;
using DevCraft.Cli.Menus;
using DevCraft.Cli.WorkItems;

namespace DevCraft.Cli.Tests.Beta12;

/// <summary>Beta 12 TASK-033 (R3.1): Main menu > Work Items, and the Work Item screens other packages open.</summary>
public sealed partial class WorkItemsMenuTests
{
    [Fact]
    public void EntriesMatchPlan()
    {
        Assert.Equal(["List Work Items", "Create Work Item", "Import from URL", "Back"], WorkItemsMenu.Entries.ToArray());
    }

    [Fact]
    public void MainMenuOpensWorkItemsAndListCallsService()
    {
        var api = new FakeApi().On("GET", "/api/workitems", Array.Empty<object>());
        var console = new FakeConsoleInteraction([], [MainMenu.WorkItems, WorkItemsMenu.ListEntry, WorkItemsMenu.Back, MainMenu.Exit]);

        new MainMenu(CliSessions.Create(api, console)).Run();

        Assert.Contains(MainMenu.WorkItems, console.SelectTitles);
        Assert.Single(api.Sent("GET", "/api/workitems"));
    }

    [Fact]
    public void OpenWorkItemIsWiredToDetail()
    {
        var id = Guid.NewGuid();
        var api = new FakeApi().On("GET", $"/api/workitems/{id}", WorkItemData.Detail(id));
        var console = new FakeConsoleInteraction([], [WorkItemDetailScreen.Back]);
        var session = CliSessions.Create(api, console);

        MainMenuSections.Wire(session.Screens);
        session.Screens.OpenWorkItem(session, id);

        Assert.Contains(WorkItemDetailScreen.ActionsTitle, console.SelectTitles);
    }

    /// <summary>TEST-073 for the Work Items folder: Ask( only at the URL prompt (TASK-106, AN-20).</summary>
    [Fact]
    public void NoSpectreAskForEdits()
    {
        var folder = Path.Combine(RepositoryRoot(), "src", "DevCraft.Cli", "WorkItems");
        var asks = Directory.GetFiles(folder, "*.cs")
            .SelectMany(file => AskCall().Matches(File.ReadAllText(file)).Select(m => $"{Path.GetFileName(file)}:{m.Value}"))
            .ToList();

        Assert.Equal(["WorkItemImportFromUrl.cs:Ask(UrlPrompt)"], asks);
    }

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "DevCraft.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new DirectoryNotFoundException("The repository root was not found above the test binaries.");
    }

    [GeneratedRegex(@"\bAsk\([^)]*\)")]
    private static partial Regex AskCall();
}
