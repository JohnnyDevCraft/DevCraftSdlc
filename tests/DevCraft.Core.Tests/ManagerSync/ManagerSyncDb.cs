using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using DevCraft.Core.Domain.ManagerSync;
using DevCraft.Core.ManagerSync;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Core.Tests.ManagerSync;

/// <summary>
/// A disposable SQLite database for the change detection tests. Every <see cref="CreateDbContext"/> call returns a new
/// context, as the service's factory does, so writes made here are "outside" writes to the scanner (TEST-088).
/// </summary>
internal sealed class ManagerSyncDb : IDbContextFactory<DevCraftDbContext>, IDisposable
{
    public static readonly DateTime Start = new(2026, 12, 5, 12, 0, 0, DateTimeKind.Utc);

    private readonly TestDirectory _directory = new();
    private readonly DbContextOptions<DevCraftDbContext> _options;

    public ManagerSyncDb()
    {
        _options = new DbContextOptionsBuilder<DevCraftDbContext>()
            .UseSqlite($"Data Source={_directory.File("devcraft.db")};Pooling=False")
            .Options;
        using var context = CreateDbContext();
        context.Database.EnsureCreated();
    }

    public FakeManagerClock Clock { get; } = new(Start);

    public string DataFolder => _directory.Path;

    public string DatabaseFile => _directory.File("devcraft.db");

    public DevCraftDbContext CreateDbContext() => new(_options);

    /// <summary>A scanner that moves the epoch marker in <see cref="DataFolder"/>, as the service's does.</summary>
    public ManagerChangeScanner Scanner() => new(this, ManagerSyncGraph.Mapper(), Clock, new ManagerEpochMarkerFile(DataFolder));

    public ManagerSyncRecordStore Store() => new(this, Clock);

    /// <summary>The outbox the pusher reads pending records from.</summary>
    public ManagerOutbox Outbox() => new(this, ManagerSyncGraph.Mapper(), Clock);

    /// <summary>Acknowledges one record at <paramref name="revision"/>, as a Processed batch would; true when accepted.</summary>
    public async Task<bool> AcknowledgeAsync(ManagerSyncEntityType type, Guid id, long revision) =>
        await Store().MarkAcknowledgedAsync([(new ManagerSyncRef(type, id), revision)]) == 1;

    /// <summary>Held records, read straight from the table.</summary>
    public List<ManagerSyncRecord> Held() => [.. Records().Where(r => r.HeldReason is not null)];

    public void Write(Action<DevCraftDbContext> change)
    {
        using var context = CreateDbContext();
        change(context);
        context.SaveChanges();
    }

    public int Sql(FormattableString sql)
    {
        using var context = CreateDbContext();
        return context.Database.ExecuteSql(sql);
    }

    public ManagerSyncRecord Record(ManagerSyncEntityType type, Guid id)
    {
        using var context = CreateDbContext();
        return context.ManagerSyncRecords.AsNoTracking().Single(r => r.EntityType == type && r.SourceId == id);
    }

    public List<ManagerSyncRecord> Records()
    {
        using var context = CreateDbContext();
        return context.ManagerSyncRecords.AsNoTracking().ToList();
    }

    public long Counter()
    {
        using var context = CreateDbContext();
        return context.ManagerSyncStates.AsNoTracking().Single().RevisionCounter;
    }

    /// <summary>A project with a remote URL (or none, for a local-only project).</summary>
    public Project AddProject(string name = "Shop", string remoteUrl = "https://github.com/o/shop.git")
    {
        var project = new Project { Name = name, RemoteRepoUrl = remoteUrl, Architecture = "arch" };
        Write(db => db.Projects.Add(project));
        return project;
    }

    public WorkItem AddWorkItem(int number, string name = "Work")
    {
        var item = new WorkItem { Number = number, Name = name, DateCreated = Start };
        Write(db => db.WorkItems.Add(item));
        return item;
    }

    /// <summary>A project with a repo, a work item linked to it, a feature on the repo, one document and one log entry.</summary>
    public ProjectTree AddTree(string name, string remoteUrl, int number)
    {
        var project = AddProject(name, remoteUrl);
        var item = AddWorkItem(number, name + " work");
        var repo = new Repo { ProjectId = project.Id, FolderName = name.ToLowerInvariant() + "-1" };
        var link = new WorkItemProject { WorkItemId = item.Id, ProjectId = project.Id, Writes = true };
        var feature = new Feature
        {
            Name = name + " feature",
            ProjectId = project.Id,
            WorkItemId = item.Id,
            RepoId = repo.Id,
            StartDate = Start,
            StatusChangedAt = Start,
        };
        var doc = new FeatureDoc { FeatureId = feature.Id, Type = FileType.Spec, Contents = "spec of " + name };
        var log = new FeatureLog { FeatureId = feature.Id, Type = LogType.Start, Status = FeatureStatus.Discovery, Content = "start", LogDate = Start };
        Write(db =>
        {
            db.Repos.Add(repo);
            db.WorkItemProjects.Add(link);
            db.Features.Add(feature);
            db.FeatureDocs.Add(doc);
            db.FeatureLogs.Add(log);
        });
        return new ProjectTree(project, item, repo, link, feature, doc, log);
    }

    public void Dispose() => _directory.Dispose();
}
