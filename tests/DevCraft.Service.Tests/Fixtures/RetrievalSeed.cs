using DevCraft.Core.Domain;

namespace DevCraft.Service.Tests.Fixtures;

/// <summary>Seeds Features and log entries for the WI-132 retrieval tests.</summary>
public static class RetrievalSeed
{
    public static readonly DateTime T0 = new(2026, 3, 1, 8, 0, 0, DateTimeKind.Utc);

    public static Guid Feature(ServiceFactory factory, FeatureStatus status = FeatureStatus.Implementation, int? iteration = 1) =>
        factory.WithDb(db =>
        {
            var project = new Project { Name = "R" + Guid.NewGuid().ToString("N")[..6], RemoteRepoUrl = "https://example.test/r" };
            var workItem = new WorkItem { Name = "Retrieval", Number = (db.WorkItems.Max(w => (int?)w.Number) ?? 0) + 1, Status = WorkItemStatus.InProgress };
            var feature = new Feature { Name = "Retrieval feature", Status = status, Project = project, WorkItem = workItem, Iteration = iteration };
            db.Features.Add(feature);
            db.SaveChanges();
            return feature.Id;
        });

    /// <summary>Adds log entries in order, one minute apart after the Feature's last entry, and returns their IDs.</summary>
    public static List<Guid> Logs(ServiceFactory factory, Guid featureId, params FeatureLog[] logs) =>
        factory.WithDb(db =>
        {
            var last = db.FeatureLogs.Where(l => l.FeatureId == featureId).Max(l => l.LogDate) ?? T0;
            foreach (var log in logs)
            {
                log.FeatureId = featureId;
                if (log.LogDate == default(DateTime) || log.LogDate == null)
                {
                    last = last.AddMinutes(1);
                    log.LogDate = last;
                }

                db.FeatureLogs.Add(log);
                db.SaveChanges();
            }

            return logs.Select(l => l.Id).ToList();
        });

    public static FeatureLog Comment(string content, FeatureStatus status = FeatureStatus.Implementation, int? iteration = 1, string? origin = null) =>
        new() { Type = LogType.Comment, Status = status, Content = content, Iteration = iteration, Origin = origin, LogDate = null };

    /// <summary>Many entries in one save, for the large-history tests.</summary>
    public static void Bulk(ServiceFactory factory, Guid featureId, int count, Func<int, string> content)
    {
        factory.WithDb(db =>
        {
            for (var i = 0; i < count; i++)
            {
                db.FeatureLogs.Add(new FeatureLog
                {
                    FeatureId = featureId, Type = LogType.Comment, Status = FeatureStatus.Implementation,
                    Content = content(i), LogDate = T0.AddSeconds(i), Iteration = 1,
                });
            }

            db.SaveChanges();
            return 0;
        });
    }
}
