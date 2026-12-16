using DevCraft.Core.Automation;
using DevCraft.Core.Domain;
using DevCraft.Core.Git;
using DevCraft.Core.Tests.ManagerSync;
using DevCraft.Core.Workflow;

namespace DevCraft.Core.Tests.Git;

/// <summary>Adding a Writes link refreshes the Project's remote before its Feature is created (WI-151 R1, R7, TEST-024).</summary>
public sealed class WritesLinkRemoteRefreshTests
{
    [Fact]
    public void AddingWritesLinkRefreshesBeforeFeature()
    {
        using var directory = new TestDirectory();
        using var db = directory.CreateContext();
        var clock = new FakeClock();
        var api = new Project { Name = "Api", RemoteRepoUrl = "https://example.test/api" };
        var web = new Project { Name = "Web", RemoteRepoUrl = "" };
        var group = new RepoGroup { Name = "A", Path = directory.File("a") };
        var apiRepo = new Repo { Project = api, RepoGroup = group, FolderName = "api" };
        var webRepo = new Repo { Project = web, RepoGroup = group, FolderName = "web" };
        db.AddRange(api, web, group, apiRepo, webRepo);
        var item = new WorkItemWorkflow(db, clock).Create(new WorkItem { Name = "Item", AutomationLevel = AutomationLevel.Full });
        item.Status = WorkItemStatus.InProgress;
        db.WorkItemProjects.Add(new WorkItemProject { WorkItemId = item.Id, ProjectId = api.Id, Writes = true });
        db.Features.Add(new Feature { Name = "Login API", ProjectId = api.Id, WorkItemId = item.Id, Repo = apiRepo, Status = FeatureStatus.Research });
        db.SaveChanges();
        var git = new FakeLocalGit();
        git.Origins[WorkingCopyAllocator.PathOf(webRepo)] = OriginResult.Found("https://token@github.com/acme/web.git");
        var webFeaturesAtRead = -1;
        git.OnOrigin = _ => webFeaturesAtRead = db.ChangeTracker.Entries<Feature>().Count(e => e.Entity.ProjectId == web.Id);
        var log = new ManagerSyncCapturingLog();

        Assert.True(new WorkItemProjectWorkflow(db, clock, git, log).Add(item.Id, web.Id, writes: true).Ok);

        using var reread = directory.CreateContext();
        Assert.Equal("https://github.com/acme/web.git", reread.Projects.Single(p => p.Id == web.Id).RemoteRepoUrl);
        Assert.Equal(0, webFeaturesAtRead);
        Assert.Single(reread.Features, f => f.WorkItemId == item.Id && f.ProjectId == web.Id);
        var line = Assert.Single(log.Entries, e => e.Action == "remote-refresh");
        Assert.Contains("Web", line.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("token@", log.AllText(), StringComparison.Ordinal);
    }
}
