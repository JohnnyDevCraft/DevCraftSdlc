using DevCraft.Core.Domain;

namespace DevCraft.Service.Tests.Fixtures;

/// <summary>
/// A Feature shaped like feature 251539 (WI-132 TASK-003): more than 234,000 characters of log history, ending with a
/// Code Review, a Security Review and an operator return note that each name a distinct correction.
/// </summary>
public static class LongHistoryFeature
{
    public const string CodeReviewCorrection = "CORRECTION-CR-41: move the retry policy out of the controller";
    public const string SecurityReviewCorrection = "CORRECTION-SR-17: stop logging the session cookie";
    public const string ReturnCorrection = "CORRECTION-OP-03: add the missing migration test";

    public static Guid Seed(ServiceFactory factory, int historyEntries = 130, int entryLength = 2_000)
    {
        return factory.WithDb(db =>
        {
            var project = new Project { Name = "Long" + Guid.NewGuid().ToString("N")[..6], RemoteRepoUrl = "https://example.test/long" };
            var workItem = new WorkItem { Name = "Long history", Number = (db.WorkItems.Max(w => (int?)w.Number) ?? 0) + 1, Status = WorkItemStatus.InProgress };
            var feature = new Feature { Name = "Long history feature", Status = FeatureStatus.Implementation, Project = project, WorkItem = workItem };
            db.Features.Add(feature);
            var date = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            FeatureLog Log(LogType type, FeatureStatus status, string content)
            {
                date = date.AddMinutes(1);
                return new FeatureLog
                {
                    Feature = feature, Type = type, Status = status, Content = content, LogDate = date,
                };
            }

            for (var i = 0; i < historyEntries; i++)
            {
                var text = $"History entry {i}. " + new string((char)('a' + (i % 26)), entryLength);
                db.FeatureLogs.Add(Log(LogType.Comment, FeatureStatus.Implementation, text));
            }

            db.FeatureLogs.Add(Log(LogType.Comment, FeatureStatus.Approval, "Code review findings.\n" + CodeReviewCorrection));
            db.FeatureLogs.Add(Log(LogType.Comment, FeatureStatus.Approval, "Security review findings.\n" + SecurityReviewCorrection));
            db.FeatureLogs.Add(Log(LogType.Comment, FeatureStatus.Approval, "Returning to implementation.\n" + ReturnCorrection));
            db.SaveChanges();
            return feature.Id;
        });
    }
}
