using DevCraft.Cli.Navigation;
using DevCraft.Cli.Scope;
using DevCraft.Cli.WorkItems;
using DevCraft.Core.Domain;

namespace DevCraft.Cli.Tests.Beta12;

/// <summary>Beta 12 TEST-024: the Work Item list screen (R3.2, R3.3, R1.5).</summary>
public sealed class WorkItemListScreenTests
{
    [Fact]
    public void ShowsColumns()
    {
        var item = WorkItemData.Summary("Fix login", titleId: "PROJ-12", system: WorkItemSystem.Jira, status: WorkItemStatus.InProgress,
            automation: AutomationLevel.Gated, featureCount: 3, activeRunLabel: "WorkItem Init running");
        var api = new FakeApi().On("GET", "/api/workitems", new[] { item });
        var console = new FakeConsoleInteraction([]);

        new WorkItemListScreen(CliSessions.Create(api, console)).Show();

        var options = Assert.Single(console.NavigationOptions);
        var row = Assert.Single(options.Items);
        Assert.Equal(item.Id.ToString(), row.Id);
        foreach (var expected in new[] { "PROJ-12", "Fix login", "Jira", "InProgress", "Gated", "3 features", WorkItemData.Created.ToLocalTime().ToString("yyyy-MM-dd"), "[WorkItem Init running]" })
        {
            Assert.Contains(expected, row.Label);
        }
    }

    [Fact]
    public void SearchAndFilter()
    {
        var a = WorkItemData.Summary("Fix login", titleId: "PROJ-1", number: 10, system: WorkItemSystem.Jira, status: WorkItemStatus.Blocked, automation: AutomationLevel.Gated);
        var b = WorkItemData.Summary("Login page", titleId: "WI-11", number: 11, system: WorkItemSystem.AdHoc, status: WorkItemStatus.Ready);
        var c = WorkItemData.Summary("Other", titleId: "WI-77", number: 77, system: WorkItemSystem.Jira, status: WorkItemStatus.Blocked, automation: AutomationLevel.Full);
        var api = new FakeApi().On("GET", "/api/workitems", new[] { a, b, c });
        var console = new FakeConsoleInteraction([],
        [
            WorkItemListScreen.Search, WorkItemListScreen.Done,
            WorkItemListScreen.ByStatus, nameof(WorkItemStatus.Blocked), WorkItemListScreen.Done,
            WorkItemListScreen.Clear, WorkItemListScreen.BySystem, nameof(WorkItemSystem.Jira), WorkItemListScreen.ByAutomation, nameof(AutomationLevel.Full), WorkItemListScreen.Done,
            WorkItemListScreen.Clear, WorkItemListScreen.Search, WorkItemListScreen.Done,
        ]);
        console.EnqueueNavigation(NavigationIntent.Filter);
        console.EnqueueFieldEdit(new Dictionary<string, string> { [WorkItemListScreen.SearchKey] = "login" });
        console.EnqueueNavigation(NavigationIntent.Filter);
        console.EnqueueNavigation(NavigationIntent.Filter);
        console.EnqueueNavigation(NavigationIntent.Filter);
        console.EnqueueFieldEdit(new Dictionary<string, string> { [WorkItemListScreen.SearchKey] = "wi-77" });

        new WorkItemListScreen(CliSessions.Create(api, console)).Show();

        string[] Ids(int index) => console.NavigationOptions[index].Items.Select(i => i.Id).ToArray();
        Assert.Equal(3, Ids(0).Length);
        Assert.Equal(new[] { a.Id.ToString(), b.Id.ToString() }, Ids(1));
        Assert.Equal(new[] { a.Id.ToString() }, Ids(2));
        Assert.Equal(new[] { c.Id.ToString() }, Ids(3));
        Assert.Equal(new[] { c.Id.ToString() }, Ids(4));
        Assert.Contains(console.NavigationOptions[2].Notes!, n => n.Contains("Status: Blocked"));
        Assert.Empty(console.AskPrompts);
    }

    [Fact]
    public void ScopedUsesProjectIdFilter()
    {
        var projectId = Guid.NewGuid();
        var api = new FakeApi().On("GET", "/api/workitems*", Array.Empty<object>());
        var console = new FakeConsoleInteraction([]);

        new WorkItemListScreen(CliSessions.Create(api, console, new LaunchScope(projectId, "Api"))).Show();

        var request = Assert.Single(api.Sent("GET", "/api/workitems"));
        Assert.Equal($"/api/workitems?projectId={projectId}", request.Path);
    }

    [Fact]
    public void SpaceOpensDetail()
    {
        var item = WorkItemData.Summary("Fix login");
        var api = new FakeApi()
            .On("GET", "/api/workitems", new[] { item })
            .On("GET", $"/api/workitems/{item.Id}", WorkItemData.Detail(item.Id));
        var console = new FakeConsoleInteraction([], [WorkItemDetailScreen.Back]);
        console.EnqueueNavigation(NavigationIntent.Open, item.Id.ToString());

        new WorkItemListScreen(CliSessions.Create(api, console)).Show();

        Assert.Single(api.Sent("GET", $"/api/workitems/{item.Id}"));
        Assert.Contains(WorkItemDetailScreen.ActionsTitle, console.SelectTitles);
        Assert.Equal(2, console.NavigationOptions.Count);
    }
}
