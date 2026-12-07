using DevCraft.Core.Automation;
using DevCraft.Core.Domain;
using DevCraft.Core.FeatureReads;

namespace DevCraft.Core.Tests.BoundedReads;

public class AssistBootstrapLinkTests
{
    [Fact]
    public void TheFeatureAssistContextLinksTheBootstrap()
    {
        using var directory = new TestDirectory();
        using var db = directory.CreateContext();
        var project = new Project { Name = "P", RemoteRepoUrl = "https://example.test/p" };
        var item = new WorkItem { Name = "W", Number = 3 };
        var feature = new Feature { Name = "F", Project = project, WorkItem = item };
        db.AddRange(project, item, feature);
        db.SaveChanges();

        var context = AssistContextBuilder.Build(db, AssistTargetType.Feature, feature.Id, "http://127.0.0.1:5517", directory.File("profile"));

        Assert.Contains("http://127.0.0.1:5517" + FeatureReadRoutes.Bootstrap(feature.Id), context!.Text, StringComparison.Ordinal);
    }
}
