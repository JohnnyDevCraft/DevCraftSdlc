using DevCraft.Core.Announce;
using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace DevCraft.Core.Tests.Announce;

/// <summary>A SQLite database whose contexts carry the capture interceptor and a recording sink.</summary>
internal sealed class CaptureHarness : IDisposable
{
    public CaptureHarness()
    {
        Interceptor = new AnnouncementCaptureInterceptor(Sink, Log);
        using var setup = Context();
        setup.Database.EnsureCreated();
    }

    public TestDirectory Directory { get; } = new();

    public RecordingAnnouncementSink Sink { get; } = new();

    public RecordingServiceLog Log { get; } = new();

    public AnnouncementCaptureInterceptor Interceptor { get; }

    public DevCraftDbContext Context(params IInterceptor[] extra) => new(new DbContextOptionsBuilder<DevCraftDbContext>()
        .UseSqlite($"Data Source={Directory.File("devcraft.db")};Pooling=False")
        .AddInterceptors([Interceptor, .. extra])
        .Options);

    /// <summary>A Work Item with one Feature at <paramref name="status"/>; the seed's own events are cleared.</summary>
    public (Guid WorkItemId, Guid FeatureId) Seed(FeatureStatus status = FeatureStatus.Research)
    {
        using var db = Context();
        var project = new Project { Name = "P" + Guid.NewGuid().ToString("N")[..6], RemoteRepoUrl = "https://example.test/p" };
        var item = new WorkItem { Name = "Item", Number = (db.WorkItems.Max(w => (int?)w.Number) ?? 0) + 1, Status = WorkItemStatus.InProgress };
        var feature = new Feature { Name = "F", Status = status, Project = project, WorkItem = item };
        db.Features.Add(feature);
        db.SaveChanges();
        Sink.Events.Clear();
        return (item.Id, feature.Id);
    }

    public void Dispose() => Directory.Dispose();
}
