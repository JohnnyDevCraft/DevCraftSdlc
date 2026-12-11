using DevCraft.Core.Domain;
using DevCraft.Core.Tests;

namespace DevCraft.Service.Tests.LocalGit;

/// <summary>A local-only repository with <c>feature/x</c> one reviewed commit ahead of main, held by a Feature in Approval.</summary>
internal static class LocalRepoSeed
{
    public sealed record Seeded(Guid FeatureId, string Copy, string Tip);

    public static Seeded Approved(ServiceFactory factory, GitSandbox sandbox, AutomationLevel automation = AutomationLevel.None, bool reviewed = true)
    {
        var name = "solo" + Guid.NewGuid().ToString("N")[..8];
        var copy = sandbox.CreateLocalOnly(name);
        sandbox.Must(copy, "checkout", "-b", "feature/x");
        sandbox.Commit(copy, "work.txt", "work\n", "Feature work");
        var tip = sandbox.Head(copy);
        var id = factory.WithDb(db =>
        {
            var project = new Project { Name = name, RemoteRepoUrl = "" };
            var group = new RepoGroup { Name = "G" + name, Path = sandbox.Root, SortOrder = 500 };
            var feature = new Feature
            {
                Name = "Solo " + name, Status = FeatureStatus.Approval, Project = project, Branch = "feature/x",
                WorkItem = new WorkItem { Name = "W " + name, Number = Random.Shared.Next(100_000, 900_000), Status = WorkItemStatus.InProgress, AutomationLevel = automation },
                Repo = new Repo { Project = project, RepoGroup = group, FolderName = name },
                ReviewedCommit = reviewed ? tip : null,
                StatusChangedAt = DateTime.UtcNow,
            };
            db.Features.Add(feature);
            db.SaveChanges();
            return feature.Id;
        });
        return new Seeded(id, copy, tip);
    }
}
