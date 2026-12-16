using System.Text.Json.Nodes;
using DevCraft.Core.Domain;
using DevCraft.Core.Domain.ManagerSync;
using DevCraft.Core.ManagerSync;
using DevCraft.Core.Workflow;

namespace DevCraft.Core.Tests.ManagerSync;

/// <summary>TEST-069 and TEST-070 (TASK-067, TASK-068, R23): a long Feature name never holds the Feature.</summary>
public class FeatureNameLimitTests
{
    private static readonly string LongName = string.Concat(Enumerable.Repeat("Ünïcødé 🚀 name ", 40));

    [Fact]
    public async Task OverLengthFeatureSyncsWithShortName()
    {
        using var db = new ManagerSyncDb();
        var tree = db.AddTree("Shop", "https://github.com/o/shop.git", 1);
        var normal = db.AddTree("Other", "https://github.com/o/other.git", 2);
        db.Write(context => context.Features.Single(f => f.Id == tree.Feature.Id).Name = LongName);
        Assert.True(LongName.EnumerateRunes().Count() > 500);
        var engine = new ManagerSyncTestEngine(db);

        await engine.ScanAndPushAsync();

        Assert.Empty(db.Held());
        var sent = engine.Api.ProcessedRecords.Single(r => r.SourceId == tree.Feature.Id);
        var name = sent.Data!["name"]!.GetValue<string>();
        Assert.Equal(ManagerSyncLimits.FeatureName, name.EnumerateRunes().Count());
        Assert.EndsWith(ManagerNameLimit.Ellipsis, name, StringComparison.Ordinal);
        Assert.StartsWith(string.Concat(LongName.EnumerateRunes().Take(ManagerSyncLimits.FeatureName - 1)), name, StringComparison.Ordinal);
        Assert.Equal(LongName, db.CreateDbContext().Features.Single(f => f.Id == tree.Feature.Id).Name);
        var other = engine.Api.ProcessedRecords.Single(r => r.SourceId == normal.Feature.Id);
        Assert.Equal("Other feature", other.Data!["name"]!.GetValue<string>());
    }

    [Theory]
    [InlineData("short", 400, "short")]
    [InlineData("abcdef", 4, "abc…")]
    [InlineData("🚀🚀🚀🚀🚀", 3, "🚀🚀…")]
    public void ShortenCountsRunes(string name, int max, string expected) =>
        Assert.Equal(expected, ManagerNameLimit.Shorten(name, max));

    [Fact]
    public void WritesLinkFeatureNameFitsLimit()
    {
        using var dir = new TestDirectory();
        using var db = dir.CreateContext();
        var clock = new FakeClock();
        var project = new Project { Name = LongName, RemoteRepoUrl = "https://example.test/p" };
        db.Projects.Add(project);
        db.SaveChanges();
        var item = new WorkItemWorkflow(db, clock).Create(new WorkItem { Name = LongName, AutomationLevel = AutomationLevel.None });
        db.Features.Add(new Feature { Name = "Existing", ProjectId = project.Id, WorkItemId = item.Id, StartDate = clock.UtcNow, StatusChangedAt = clock.UtcNow });
        db.SaveChanges();
        var other = new Project { Name = "Web " + LongName, RemoteRepoUrl = "https://example.test/w" };
        db.Projects.Add(other);
        db.SaveChanges();

        Assert.True(new WorkItemProjectWorkflow(db, clock).Add(item.Id, other.Id, writes: true, confirm: true).Ok);

        var created = db.Features.Single(f => f.ProjectId == other.Id);
        Assert.True(created.Name.EnumerateRunes().Count() <= ManagerSyncLimits.FeatureName);
        Assert.Equal("Existing", db.Features.Single(f => f.ProjectId == project.Id).Name);
    }
}
