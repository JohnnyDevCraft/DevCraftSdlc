using DevCraft.Core.Automation;
using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using DevCraft.Core.Workflow;

namespace DevCraft.Core.Tests;

/// <summary>The Work Item's Project list (CL-001 to CL-009, AFC-7 to AFC-7i).</summary>
public class WorkItemProjectTests : IDisposable
{
    private readonly TestDirectory _dir = new();
    private readonly DevCraftDbContext _db;
    private readonly FakeClock _clock = new();

    public WorkItemProjectTests()
    {
        _db = _dir.CreateContext();
        Api = new Project { Name = "Api", RemoteRepoUrl = "https://example.test/api" };
        Web = new Project { Name = "Web", RemoteRepoUrl = "https://example.test/web" };
        _db.Projects.AddRange(Api, Web);
        _db.SaveChanges();
    }

    private Project Api { get; }
    private Project Web { get; }

    private WorkItemProjectWorkflow Links => new(_db, _clock);

    private WorkItem NewItem(WorkItemStatus status = WorkItemStatus.Unapproved)
    {
        var item = new WorkItemWorkflow(_db, _clock).Create(new WorkItem { Name = "Item", AutomationLevel = AutomationLevel.Full });
        item.Status = status;
        _db.SaveChanges();
        return item;
    }

    public void Dispose()
    {
        _db.Dispose();
        _dir.Dispose();
    }

    [Fact]
    public void MarkReady_FailsWithNoLinkedProjects()
    {
        var item = NewItem();

        var result = new WorkItemWorkflow(_db, _clock).MarkReady(item.Id);

        Assert.False(result.Ok);
        Assert.Equal("Link at least one Project before marking this Work Item Ready.", result.Error);
        Assert.Equal(WorkItemStatus.Unapproved, _db.WorkItems.Single().Status);
    }

    [Fact]
    public void MarkReady_SucceedsWithOneLinkedProject()
    {
        var item = NewItem();
        Assert.True(Links.Add(item.Id, Api.Id, writes: true).Ok);

        Assert.True(new WorkItemWorkflow(_db, _clock).MarkReady(item.Id).Ok);
    }

    [Fact]
    public void AddProjectLink_StoresOperatorLink()
    {
        var item = NewItem();

        Assert.True(Links.Add(item.Id, Web.Id, writes: false).Ok);

        var link = _db.WorkItemProjects.Single(p => p.WorkItemId == item.Id);
        Assert.Equal(Web.Id, link.ProjectId);
        Assert.False(link.Writes);
        Assert.Equal(ProjectLinkSource.Operator, link.AddedBy);
        Assert.False(link.ChangedByAgent);
    }

    [Fact]
    public void AddProjectLink_RejectsUnknownProject()
    {
        var item = NewItem();

        var result = Links.Add(item.Id, Guid.NewGuid(), writes: true);

        Assert.False(result.Ok);
        Assert.Equal("Unknown Project.", result.Error);
    }

    [Fact]
    public void AddProjectLink_RejectsDuplicate()
    {
        var item = NewItem();
        Links.Add(item.Id, Api.Id, writes: true);

        var result = Links.Add(item.Id, Api.Id, writes: false);

        Assert.False(result.Ok);
        Assert.Single(_db.WorkItemProjects.Where(p => p.WorkItemId == item.Id));
    }

    [Fact]
    public void SetWrites_SwitchesAndClearsAgentMark()
    {
        var item = NewItem();
        Links.Add(item.Id, Api.Id, writes: true);
        var link = _db.WorkItemProjects.Single();
        link.ChangedByAgent = true;
        link.Writes = false;
        _db.SaveChanges();

        Assert.True(Links.SetWrites(item.Id, Api.Id, writes: true).Ok);

        link = _db.WorkItemProjects.Single();
        Assert.True(link.Writes);
        Assert.False(link.ChangedByAgent);
    }

    [Fact]
    public void Remove_DeletesTheLink()
    {
        var item = NewItem();
        Links.Add(item.Id, Api.Id, writes: true);

        Assert.True(Links.Remove(item.Id, Api.Id).Ok);

        Assert.Empty(_db.WorkItemProjects);
    }

    [Theory]
    [InlineData(WorkItemStatus.Complete)]
    [InlineData(WorkItemStatus.Canceled)]
    public void ProjectLinks_RefusedOnClosedWorkItem(WorkItemStatus status)
    {
        var item = NewItem(status);

        var result = Links.Add(item.Id, Api.Id, writes: true);

        Assert.False(result.Ok);
        Assert.Equal("The Project list of a closed Work Item cannot change.", result.Error);
    }

    [Fact]
    public void Replace_AppliesTheWholeList()
    {
        var item = NewItem();
        Links.Add(item.Id, Api.Id, writes: true);

        var result = Links.Replace(item.Id, [new ProjectLinkRequest(Web.Id, false)], confirm: false);

        Assert.True(result.Ok);
        var link = _db.WorkItemProjects.Single(p => p.WorkItemId == item.Id);
        Assert.Equal(Web.Id, link.ProjectId);
        Assert.False(link.Writes);
    }

    /// <summary>An In Progress Work Item with an open Feature on Api (Writes) in group A.</summary>
    private (WorkItem Item, Feature Feature, RepoGroup Group) InProgressItem()
    {
        var group = new RepoGroup { Name = "A", Path = "/a" };
        var apiRepo = new Repo { Project = Api, RepoGroup = group, FolderName = "api" };
        _db.Repos.AddRange(apiRepo, new Repo { Project = Web, RepoGroup = group, FolderName = "web" });
        var item = NewItem(WorkItemStatus.InProgress);
        item.Dossier = "# Dossier";
        item.Description = "Users sign in.";
        _db.WorkItemProjects.Add(new WorkItemProject { WorkItemId = item.Id, ProjectId = Api.Id, Writes = true });
        var feature = new Feature { Name = "Login API", ProjectId = Api.Id, WorkItemId = item.Id, Repo = apiRepo, Status = FeatureStatus.Research };
        _db.Features.Add(feature);
        _db.SaveChanges();
        return (item, feature, group);
    }

    [Fact]
    public void InProgress_AddWritesLink_CreatesDiscoveryFeatureWithDossier()
    {
        var (item, _, _) = InProgressItem();

        Assert.True(Links.Add(item.Id, Web.Id, writes: true).Ok);

        var created = _db.Features.Single(f => f.WorkItemId == item.Id && f.ProjectId == Web.Id);
        Assert.Equal("Item - Web", created.Name);
        Assert.Equal(FeatureStatus.Discovery, created.Status);
        Assert.Null(created.RepoId);
        Assert.Contains(_db.FeatureDocs, d => d.FeatureId == created.Id && d.Type == FileType.WorkItemDossier && d.Contents == "# Dossier");
    }

    [Fact]
    public void InProgress_LaterFeature_PlacedInWorkItemsGroup()
    {
        var (item, _, group) = InProgressItem();
        var other = new RepoGroup { Name = "0-first", Path = "/first", SortOrder = -1 };
        _db.Repos.Add(new Repo { Project = Web, RepoGroup = other, FolderName = "web" });
        _db.SaveChanges();
        Links.Add(item.Id, Web.Id, writes: true);

        new WorkingCopyAllocator(_db, new FakeGitInspector()).Allocate(new TickReport());

        var created = _db.Features.Single(f => f.WorkItemId == item.Id && f.ProjectId == Web.Id);
        Assert.Equal(group.Id, _db.Repos.Single(r => r.Id == created.RepoId).RepoGroupId);
    }

    [Fact]
    public void InProgress_DowngradeWithoutConfirm_ChangesNothing()
    {
        var (item, feature, _) = InProgressItem();

        var result = Links.SetWrites(item.Id, Api.Id, writes: false);

        Assert.False(result.Ok);
        Assert.Contains("Login API", result.Warning);
        Assert.True(_db.WorkItemProjects.Single(p => p.WorkItemId == item.Id).Writes);
        Assert.Equal(FeatureStatus.Research, _db.Features.Single(f => f.Id == feature.Id).Status);
    }

    [Fact]
    public void InProgress_DowngradeConfirmed_CancelsFeature()
    {
        var (item, feature, _) = InProgressItem();
        Links.Add(item.Id, Web.Id, writes: true);

        Assert.True(Links.SetWrites(item.Id, Api.Id, writes: false, confirm: true).Ok);

        Assert.False(_db.WorkItemProjects.Single(p => p.WorkItemId == item.Id && p.ProjectId == Api.Id).Writes);
        Assert.Equal(FeatureStatus.Canceled, _db.Features.Single(f => f.Id == feature.Id).Status);
    }

    [Fact]
    public void InProgress_RemoveConfirmed_CancelsFeature()
    {
        var (item, feature, _) = InProgressItem();
        Links.Add(item.Id, Web.Id, writes: true);

        Assert.False(Links.Remove(item.Id, Api.Id).Ok);
        Assert.True(Links.Remove(item.Id, Api.Id, confirm: true).Ok);

        Assert.Equal(FeatureStatus.Canceled, _db.Features.Single(f => f.Id == feature.Id).Status);
    }

    [Fact]
    public void InProgress_ReferenceOnlyChange_TouchesOnlyLink()
    {
        var (item, _, _) = InProgressItem();

        Assert.True(Links.Add(item.Id, Web.Id, writes: false).Ok);
        Assert.True(Links.Remove(item.Id, Web.Id).Ok);

        Assert.Single(_db.Features.Where(f => f.WorkItemId == item.Id));
    }
}
