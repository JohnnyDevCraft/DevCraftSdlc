using DevCraft.Core.Automation;
using DevCraft.Core.Domain;
using DevCraft.Core.Git;
using Harness = DevCraft.Core.Tests.EngineHarness;

namespace DevCraft.Core.Tests.Git;

/// <summary>Work Item Init refreshes every linked Project's remote before any Feature is created (WI-151 R1, R4, R7, TEST-023, TEST-025).</summary>
public sealed class WorkInitRemoteRefreshTests
{
    [Fact]
    public async Task WorkInitRefreshesEveryLinkedProjectBeforeFirstFeature()
    {
        using var h = new Harness();
        var (item, api, docs) = Seed(h);
        var git = new FakeLocalGit();
        git.Origins[WorkingCopyAllocator.PathOf(h.Context.Repos.Single(r => r.ProjectId == api.Id))] = OriginResult.Found("https://github.com/acme/api.git");
        git.Origins[WorkingCopyAllocator.PathOf(h.Context.Repos.Single(r => r.ProjectId == docs.Id))] = OriginResult.Found("git@github.com:acme/docs.git");
        var featuresAtRead = new List<int>();
        git.OnOrigin = _ => featuresAtRead.Add(h.Context.ChangeTracker.Entries<Feature>().Count(e => e.Entity.WorkItemId == item.Id));
        h.LocalGit = git;

        await h.Engine().TickAsync();

        using var reread = h.Directory.CreateContext();
        Assert.Equal("https://github.com/acme/api.git", reread.Projects.Single(p => p.Id == api.Id).RemoteRepoUrl);
        Assert.Equal("git@github.com:acme/docs.git", reread.Projects.Single(p => p.Id == docs.Id).RemoteRepoUrl);
        Assert.Single(reread.Features, f => f.WorkItemId == item.Id);
        Assert.Equal(2, featuresAtRead.Count);
        Assert.All(featuresAtRead, count => Assert.Equal(0, count));
    }

    [Fact]
    public async Task InitRefreshOutcomeIsInServiceLog()
    {
        using var h = new Harness();
        var (item, api, docs) = Seed(h);
        api.RemoteRepoUrl = "https://github.com/acme/api.git";
        h.Context.SaveChanges();
        var git = new FakeLocalGit();
        git.Origins[WorkingCopyAllocator.PathOf(h.Context.Repos.Single(r => r.ProjectId == api.Id))] = OriginResult.Found("https://user:hunter2@github.com/acme/elsewhere.git");
        h.LocalGit = git;

        await h.Engine().TickAsync();

        var line = Assert.Single(h.Log.Entries, e => e.Action == "remote-refresh");
        Assert.Contains("Work Item Init", line.Message, StringComparison.Ordinal);
        Assert.Contains("Api", line.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(h.Log.Entries, e => e.Message.Contains("hunter2", StringComparison.Ordinal));
        using var reread = h.Directory.CreateContext();
        Assert.Equal("https://github.com/acme/api.git", reread.Projects.Single(p => p.Id == api.Id).RemoteRepoUrl);
        Assert.Single(reread.Features, f => f.WorkItemId == item.Id);
    }

    [Fact]
    public async Task InitContinuesWhenRefreshThrows()
    {
        using var h = new Harness();
        var (item, _, _) = Seed(h);
        h.LocalGit = new FakeLocalGit { OriginFailure = new IOException("disk gone") };

        await h.Engine().TickAsync();

        using var reread = h.Directory.CreateContext();
        Assert.Single(reread.Features, f => f.WorkItemId == item.Id);
    }

    private static (WorkItem Item, Project Api, Project Docs) Seed(Harness h)
    {
        var api = new Project { Name = "Api", RemoteRepoUrl = "" };
        var docs = new Project { Name = "Docs", RemoteRepoUrl = "" };
        h.AddRepo(api, h.Group, "api");
        h.AddRepo(docs, h.Group, "docs");
        var item = new WorkItem { Name = "Planned", Number = 70, Status = WorkItemStatus.Ready, AutomationLevel = AutomationLevel.None };
        item.Projects.Add(new WorkItemProject { ProjectId = api.Id, Writes = true });
        item.Projects.Add(new WorkItemProject { ProjectId = docs.Id, Writes = false });
        item.InitPlan = new WorkInitPlan(
            [new WorkInitProject(api.Id, true), new WorkInitProject(docs.Id, false)],
            [new WorkInitFeature(api.Id, "New work", "d", "# spec")]).ToJson();
        h.Context.WorkItems.Add(item);
        h.Context.SaveChanges();
        return (item, api, docs);
    }
}
