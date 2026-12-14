using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using DevCraft.Core.Workflow;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Core.Tests.Wi151;

/// <summary>TEST-065, TEST-066 and TEST-068 (TASK-065, TASK-066, R14): a removed and re-added link keeps its ID.</summary>
public class LinkIdentityTests : IDisposable
{
    private readonly TestDirectory _dir = new();
    private readonly FakeClock _clock = new();
    private readonly Guid _itemId;
    private readonly Guid _projectId;

    public LinkIdentityTests()
    {
        using var db = _dir.CreateContext();
        var project = new Project { Name = "Docs", RemoteRepoUrl = "https://example.test/docs" };
        db.Projects.Add(project);
        db.SaveChanges();
        var item = new WorkItemWorkflow(db, _clock).Create(new WorkItem { Name = "Item", AutomationLevel = AutomationLevel.None });
        _itemId = item.Id;
        _projectId = project.Id;
    }

    [Fact]
    public void ReAddReusesOriginalLinkId()
    {
        using var db = _dir.CreateContext();
        var links = new WorkItemProjectWorkflow(db, _clock);
        Assert.True(links.Add(_itemId, _projectId, writes: false).Ok);
        var original = db.WorkItemProjects.Single().Id;

        Assert.True(links.Remove(_itemId, _projectId).Ok);
        var memory = Assert.Single(db.RemovedWorkItemProjectLinks.ToList());
        Assert.Equal(original, memory.LinkId);
        Assert.Empty(db.WorkItemProjects.ToList());

        Assert.True(links.Add(_itemId, _projectId, writes: false).Ok);

        Assert.Equal(original, db.WorkItemProjects.Single().Id);
        Assert.Empty(db.RemovedWorkItemProjectLinks.ToList());
    }

    [Fact]
    public void ReAddAfterRestartReusesTheId()
    {
        Guid original;
        using (var db = _dir.CreateContext())
        {
            var links = new WorkItemProjectWorkflow(db, _clock);
            links.Add(_itemId, _projectId, writes: false);
            original = db.WorkItemProjects.Single().Id;
            links.Remove(_itemId, _projectId);
        }

        using (var db = _dir.CreateContext())
        {
            Assert.True(new WorkItemProjectWorkflow(db, _clock).Add(_itemId, _projectId, writes: false).Ok);
        }

        using (var db = _dir.CreateContext())
        {
            Assert.Equal(original, db.WorkItemProjects.AsNoTracking().Single().Id);
            Assert.Empty(db.RemovedWorkItemProjectLinks.ToList());
        }
    }

    [Fact]
    public void SecondRemovalReplacesTheMemory()
    {
        using var db = _dir.CreateContext();
        var links = new WorkItemProjectWorkflow(db, _clock);
        links.Add(_itemId, _projectId, writes: false);
        var original = db.WorkItemProjects.Single().Id;
        links.Remove(_itemId, _projectId);
        links.Add(_itemId, _projectId, writes: false);
        _clock.Advance(TimeSpan.FromMinutes(1));
        links.Remove(_itemId, _projectId);

        var memory = Assert.Single(db.RemovedWorkItemProjectLinks.ToList());
        Assert.Equal(original, memory.LinkId);
        Assert.Equal(_clock.UtcNow, memory.RemovedAt);
    }

    [Fact]
    public void NoOtherLinkConstructor()
    {
        var src = Path.Combine(RepoRoot(), "src");
        var offenders = Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Where(f => System.Text.RegularExpressions.Regex.IsMatch(File.ReadAllText(f), @"new\s+WorkItemProject\s*[({]"))
            .Select(f => Path.GetRelativePath(src, f).Replace('\\', '/'))
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.Equal(["DevCraft.Core/Data/UpgradeData.cs", "DevCraft.Core/Workflow/WorkItemProjectLinkFactory.cs"], offenders);
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "DevCraft.slnx")))
        {
            dir = dir.Parent;
        }

        return dir!.FullName;
    }

    public void Dispose() => _dir.Dispose();
}
