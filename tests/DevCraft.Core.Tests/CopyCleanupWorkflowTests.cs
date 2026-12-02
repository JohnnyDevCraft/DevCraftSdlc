using DevCraft.Core.Domain;
using DevCraft.Core.Workflow;

namespace DevCraft.Core.Tests;

/// <summary>Completing a Feature marks its working copy for recycling (Spec C, Req 9; D5, D15).</summary>
public class CopyCleanupWorkflowTests
{
    private static Repo AddRepo(DevCraft.Core.Data.DevCraftDbContext context, Project project, string folder = "repo")
    {
        var group = context.RepoGroups.FirstOrDefault() ?? new RepoGroup { Name = "A", Path = "/a" };
        var repo = new Repo { Project = project, RepoGroup = group, FolderName = folder };
        context.Repos.Add(repo);
        context.SaveChanges();
        return repo;
    }

    [Fact]
    public void CompleteFromApproval_MarksCopyCleanupPending()
    {
        using var directory = new TestDirectory();
        using var context = directory.CreateContext();
        var (project, _, feature) = Seed.Feature(context, FeatureStatus.Approval);
        var repo = AddRepo(context, project);
        feature.Repo = repo;
        context.SaveChanges();
        var clock = new FakeClock();

        var result = new FeatureWorkflow(context, clock).CompleteFromApproval(feature.Id, pullRequestMerged: true, confirmed: false);

        Assert.True(result.Ok);
        using var reread = directory.CreateContext();
        var stored = reread.Repos.Single(r => r.Id == repo.Id);
        Assert.Equal(RepoCleanupStatus.Pending, stored.CleanupStatus);
        Assert.Equal(feature.Id, stored.CleanupFeatureId);
        Assert.Equal(clock.UtcNow, stored.CleanupAt);
    }

    [Fact]
    public void CompleteFromApproval_TwoFeaturesTwoCopies_MarksEachCopy()
    {
        using var directory = new TestDirectory();
        using var context = directory.CreateContext();
        var (apiProject, _, api) = Seed.Feature(context, FeatureStatus.Approval);
        var (webProject, _, web) = Seed.Feature(context, FeatureStatus.Approval);
        api.Repo = AddRepo(context, apiProject, "api");
        web.Repo = AddRepo(context, webProject, "web");
        context.SaveChanges();
        var workflow = new FeatureWorkflow(context, new FakeClock());

        workflow.CompleteFromApproval(api.Id, true, false);
        workflow.CompleteFromApproval(web.Id, true, false);

        Assert.Equal(api.Id, context.Repos.Single(r => r.FolderName == "api").CleanupFeatureId);
        Assert.Equal(web.Id, context.Repos.Single(r => r.FolderName == "web").CleanupFeatureId);
        Assert.All(context.Repos.ToList(), r => Assert.Equal(RepoCleanupStatus.Pending, r.CleanupStatus));
    }

    [Fact]
    public void CompleteFromApproval_SiblingStillOnCopy_DoesNotMarkPending()
    {
        using var directory = new TestDirectory();
        using var context = directory.CreateContext();
        var (project, workItem, first) = Seed.Feature(context, FeatureStatus.Approval);
        var repo = AddRepo(context, project);
        first.Repo = repo;
        var sibling = new Feature { Name = "Sibling", Status = FeatureStatus.Approval, Project = project, WorkItem = workItem, Repo = repo };
        context.Features.Add(sibling);
        context.SaveChanges();
        var workflow = new FeatureWorkflow(context, new FakeClock());

        workflow.CompleteFromApproval(first.Id, true, false);
        var afterFirst = context.Repos.Single().CleanupStatus;
        workflow.CompleteFromApproval(sibling.Id, true, false);

        Assert.Equal(RepoCleanupStatus.None, afterFirst);
        Assert.Equal(RepoCleanupStatus.Pending, context.Repos.Single().CleanupStatus);
        Assert.Equal(sibling.Id, context.Repos.Single().CleanupFeatureId);
    }
}
