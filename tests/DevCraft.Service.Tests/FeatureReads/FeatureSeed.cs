using DevCraft.Core.Domain;

namespace DevCraft.Service.Tests.FeatureReads;

/// <summary>Seeds Features and log rows with explicit dates for the bounded read tests.</summary>
public static class FeatureSeed
{
    public static readonly DateTime Base = new(2026, 3, 1, 12, 0, 0, DateTimeKind.Utc);

    public static Guid Feature(ServiceFactory factory, FeatureStatus status = FeatureStatus.Implementation, Action<Feature>? arrange = null) =>
        factory.WithDb(db =>
        {
            var suffix = Guid.NewGuid().ToString("N")[..8];
            var project = new Project { Name = "Reads " + suffix, RemoteRepoUrl = "https://example.test/" + suffix, Architecture = "# Arch " + suffix };
            var item = new WorkItem { Name = "Item " + suffix, Number = Random.Shared.Next(100_000, 900_000), Status = WorkItemStatus.InProgress };
            item.Projects.Add(new WorkItemProject { Project = project, Writes = true });
            var feature = new Feature { Name = "Feature " + suffix, Status = status, Project = project, WorkItem = item };
            arrange?.Invoke(feature);
            db.Features.Add(feature);
            db.SaveChanges();
            return feature.Id;
        });

    /// <summary>Adds comments one minute apart, oldest first; returns their IDs in that order.</summary>
    public static List<Guid> Comments(ServiceFactory factory, Guid featureId, int count, Func<int, string>? content = null, DateTime? start = null) =>
        factory.WithDb(db =>
        {
            var at = start ?? Base;
            var logs = Enumerable.Range(0, count).Select(i => new FeatureLog
            {
                FeatureId = featureId,
                Type = LogType.Comment,
                Status = FeatureStatus.Implementation,
                Content = content?.Invoke(i) ?? $"Comment {i}",
                LogDate = at.AddMinutes(i),
            }).ToList();
            db.FeatureLogs.AddRange(logs);
            db.SaveChanges();
            return logs.Select(l => l.Id).ToList();
        });

    public static Guid Log(ServiceFactory factory, FeatureLog log) =>
        factory.WithDb(db =>
        {
            db.FeatureLogs.Add(log);
            db.SaveChanges();
            return log.Id;
        });
}
