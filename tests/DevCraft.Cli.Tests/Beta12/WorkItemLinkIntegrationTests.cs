using DevCraft.Cli.Navigation;
using DevCraft.Cli.WorkItems;
using DevCraft.Core.Domain;
using DevCraft.Service.Tests;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Cli.Tests.Beta12;

/// <summary>Beta 12 TEST-026: Project links through the per-link endpoints, against the real service (R3.6, AN-02).</summary>
[Collection("Service")]
public sealed class WorkItemLinkIntegrationTests : IClassFixture<ServiceFactory>
{
    private readonly ServiceFactory _factory;

    public WorkItemLinkIntegrationTests(ServiceFactory factory) => _factory = factory;

    private (Guid Item, Guid Api, Guid Web) Seed(WorkItemStatus status = WorkItemStatus.Unapproved, bool linkBoth = false, bool openFeatureOnApi = false) =>
        _factory.WithDb(db =>
        {
            var api = WorkItemData.Project("Link Api " + Guid.NewGuid().ToString("N")[..6]);
            var web = WorkItemData.Project("Link Web " + Guid.NewGuid().ToString("N")[..6]);
            var item = new WorkItem { Name = "Links", Number = Random.Shared.Next(100_000, 900_000), Status = status };
            if (linkBoth)
            {
                item.Projects.Add(new WorkItemProject { Project = api, Writes = true });
                item.Projects.Add(new WorkItemProject { Project = web, Writes = true });
            }

            db.Projects.AddRange(api, web);
            db.WorkItems.Add(item);
            if (openFeatureOnApi)
            {
                db.Features.Add(new Feature { Name = "Api feature", Project = api, WorkItem = item, Status = FeatureStatus.Implementation });
            }

            db.SaveChanges();
            return (item.Id, api.Id, web.Id);
        });

    private List<(Guid ProjectId, bool Writes)> Links(Guid itemId) => _factory.WithDb(db =>
        db.WorkItemProjects.AsNoTracking().Where(p => p.WorkItemId == itemId).Select(p => new { p.ProjectId, p.Writes }).ToList()
            .Select(p => (p.ProjectId, p.Writes)).ToList());

    [Fact]
    public void AddRemoveToggleWrites()
    {
        using var harness = new CliIntegrationHarness(_factory);
        var (itemId, api, web) = Seed();
        var console = new FakeConsoleInteraction([], [WorkItemLinksScreen.Writes, WorkItemLinksScreen.ReferenceOnly, WorkItemLinksScreen.MakeReferenceOnly, WorkItemLinksScreen.Remove]);
        console.EnqueueNavigation(NavigationIntent.New);
        console.EnqueueNavigation(NavigationIntent.Open, api.ToString());
        console.EnqueueNavigation(NavigationIntent.New);
        console.EnqueueNavigation(NavigationIntent.Open, web.ToString());
        console.EnqueueNavigation(NavigationIntent.Open, api.ToString());
        console.EnqueueNavigation(NavigationIntent.Open, web.ToString());

        new WorkItemLinksScreen(harness.Session(console)).Manage(itemId);

        Assert.Equal(new[] { (api, false) }, Links(itemId));
        Assert.Contains(console.NavigationOptions[^1].Items, i => i.Id == api.ToString() && i.Label.Contains("Reference Only"));
    }

    [Fact]
    public void EditNeverDropsOtherLink()
    {
        using var harness = new CliIntegrationHarness(_factory);
        var (itemId, api, web) = Seed(linkBoth: true);
        var console = new FakeConsoleInteraction([], [WorkItemLinksScreen.MakeReferenceOnly]);
        console.EnqueueNavigation(NavigationIntent.Open, web.ToString());

        new WorkItemLinksScreen(harness.Session(console)).Manage(itemId);

        Assert.Equal(new[] { (api, true), (web, false) }, Links(itemId).OrderBy(l => !l.Writes).ToArray());
        Assert.DoesNotContain(harness.Recorder.Requests, r => r.Method == "PUT" && r.Path == $"/api/workitems/{itemId}");
    }

    [Fact]
    public void InitializedWorkWarnsAndConfirms()
    {
        using var harness = new CliIntegrationHarness(_factory);
        var (itemId, api, web) = Seed(WorkItemStatus.InProgress, linkBoth: true, openFeatureOnApi: true);
        var console = new FakeConsoleInteraction([], [WorkItemLinksScreen.Remove, "Yes"]);
        console.EnqueueNavigation(NavigationIntent.Open, api.ToString());

        new WorkItemLinksScreen(harness.Session(console)).Manage(itemId);

        Assert.Contains(console.SelectTitles, t => t.Contains("This change cancels the open Feature 'Api feature'"));
        Assert.Equal(new[] { (web, true) }, Links(itemId));
        var deletes = harness.Recorder.Requests.Where(r => r.Method == "DELETE").Select(r => r.Path).ToList();
        Assert.Equal(new[] { $"/api/workitems/{itemId}/projects/{api}", $"/api/workitems/{itemId}/projects/{api}?confirm=true" }, deletes);
        Assert.Equal(FeatureStatus.Canceled, _factory.WithDb(db => db.Features.AsNoTracking().Single(f => f.WorkItemId == itemId && f.ProjectId == api).Status));
    }

    [Fact]
    public void LockedWhileClosed()
    {
        using var harness = new CliIntegrationHarness(_factory);
        var (itemId, _, _) = Seed(WorkItemStatus.Complete, linkBoth: true);
        var console = new FakeConsoleInteraction([]);

        new WorkItemLinksScreen(harness.Session(console)).Manage(itemId);

        Assert.Contains(WorkItemLinksScreen.ClosedLock, console.StatusMessages);
        Assert.Empty(console.NavigationOptions);
        Assert.DoesNotContain(harness.Recorder.Requests, r => r.Method != "GET");
        Assert.Equal(2, Links(itemId).Count);
    }
}
