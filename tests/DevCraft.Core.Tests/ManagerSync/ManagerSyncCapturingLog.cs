using DevCraft.Core.Logging;

namespace DevCraft.Core.Tests.ManagerSync;

/// <summary>Keeps every service log entry in memory so a test can search all of its text.</summary>
public sealed class ManagerSyncCapturingLog : IServiceActivityLog
{
    public List<ServiceLogEntry> Entries { get; } = [];

    public DateTime Now => new(2026, 12, 5, 10, 0, 0, DateTimeKind.Utc);

    public void Write(ServiceLogEntry entry) => Entries.Add(entry);

    public ActivityScope Begin(string category, string action, string message, IReadOnlyDictionary<string, string>? relatedIds = null) =>
        new(this, category, action, message, relatedIds);

    public string AllText() => string.Join("\n", Entries.Select(e =>
        $"{e.Level} {e.Category} {e.Action} {e.Message} {e.Exception} {string.Join(",", e.RelatedIds?.Select(p => $"{p.Key}={p.Value}") ?? [])}"));
}
