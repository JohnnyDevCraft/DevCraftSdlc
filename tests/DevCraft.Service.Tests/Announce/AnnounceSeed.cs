using DevCraft.Core.Domain;

namespace DevCraft.Service.Tests.Announce;

/// <summary>Minimal Features, Work Items and open runs for the report route tests (WI-140).</summary>
public static class AnnounceSeed
{
    public sealed record Seeded(Guid WorkItemId, Guid? FeatureId, Guid RunId, Guid ProjectId);

    /// <summary>A Feature at <paramref name="status"/> with an open run of <paramref name="kind"/>; a Blocked Feature gets its Block entry.</summary>
    public static Seeded FeatureRun(ServiceFactory factory, FeatureStatus status, AgentRunKind kind, AutomationLevel automation = AutomationLevel.None, FeatureStatus blockedFrom = FeatureStatus.Research) =>
        factory.WithDb(db =>
        {
            var project = new Project { Name = "A" + Guid.NewGuid().ToString("N")[..6], RemoteRepoUrl = "https://example.test/a" };
            var workItem = new WorkItem { Name = "Feature – Login API", Number = NextNumber(db), Status = WorkItemStatus.InProgress, AutomationLevel = automation };
            workItem.Projects.Add(new WorkItemProject { Project = project, Writes = true });
            var feature = new Feature { Name = "Login", Status = status, Project = project, WorkItem = workItem, StatusChangedAt = DateTime.UtcNow };
            db.Features.Add(feature);
            if (status == FeatureStatus.Blocked)
            {
                feature.Logs.Add(new FeatureLog { Type = LogType.Block, Status = blockedFrom, Content = "Which database?", LogDate = DateTime.UtcNow.AddMinutes(-1) });
            }

            var run = new AgentRun { Kind = kind, Feature = feature, Status = status, StartedAt = DateTime.UtcNow };
            db.AgentRuns.Add(run);
            db.SaveChanges();
            return new Seeded(workItem.Id, feature.Id, run.Id, project.Id);
        });

    /// <summary>A Work Item with one Writes Project and an open run of <paramref name="kind"/> (WorkInit or Import).</summary>
    public static Seeded WorkItemRun(ServiceFactory factory, AgentRunKind kind, WorkItemStatus status = WorkItemStatus.Ready) =>
        factory.WithDb(db =>
        {
            var project = new Project { Name = "W" + Guid.NewGuid().ToString("N")[..6], RemoteRepoUrl = "https://example.test/w" };
            var workItem = new WorkItem { Name = "Bug - Crash on save", Number = NextNumber(db), Status = status };
            workItem.Projects.Add(new WorkItemProject { Project = project, Writes = true });
            db.WorkItems.Add(workItem);
            var run = new AgentRun { Kind = kind, WorkItem = workItem, StartedAt = DateTime.UtcNow };
            db.AgentRuns.Add(run);
            db.SaveChanges();
            return new Seeded(workItem.Id, null, run.Id, project.Id);
        });

    private static int NextNumber(DevCraft.Core.Data.DevCraftDbContext db) => (db.WorkItems.Max(w => (int?)w.Number) ?? 0) + 1;
}
