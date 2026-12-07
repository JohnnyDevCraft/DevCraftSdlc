using DevCraft.Core;
using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using DevCraft.Core.Domain.ManagerSync;
using DevCraft.Core.ManagerSync.Api;
using DevCraft.Core.ManagerSync.Directives;
using DevCraft.Service.ManagerSync.Directives;
using Microsoft.Extensions.DependencyInjection;

namespace DevCraft.Service.Tests.ManagerSync.Directives;

/// <summary>
/// One directive scenario on the shared test service: its own Manager origin (so journal entries never mix between
/// tests), a fake directive API, the opt-ins, seeded records and an executor built from the service's real operations.
/// </summary>
public sealed class DirectiveHarness
{
    private readonly DirectiveServiceFactory _factory;

    public DirectiveHarness(DirectiveServiceFactory factory, bool localOptIn = true)
    {
        _factory = factory;
        _factory.CreateClient().Dispose();
        SetLocalOptIn(localOptIn);
    }

    public FakeDirectiveApi Api { get; } = new();

    public string Origin { get; } = $"https://manager-{Guid.NewGuid():N}.test";

    public static readonly ManagerSyncCallContext Call = new(new Uri("https://manager.test"), "access-token", Guid.NewGuid());

    public IServiceProvider Services => _factory.Services;

    public ManagerDirectiveCycleContext Context(TimeSpan? offset = null, bool serverEnabled = true) =>
        new(_ => Task.FromResult(Call), Origin, offset ?? TimeSpan.Zero, serverEnabled);

    /// <summary>A new executor, as after a service restart; the journal can be wrapped to inject a crash.</summary>
    public ManagerDirectiveExecutor Executor(IManagerDirectiveJournal? journal = null, IClock? clock = null)
    {
        var args = new List<object> { Api };
        if (journal is not null)
        {
            args.Add(journal);
        }

        if (clock is not null)
        {
            args.Add(clock);
            args.Add(new ManagerDirectivePreCheck(
                Services.GetRequiredService<Microsoft.EntityFrameworkCore.IDbContextFactory<DevCraftDbContext>>(),
                Services.GetRequiredService<Core.ManagerSync.ManagerChangeScanner>(),
                clock));
        }

        return ActivatorUtilities.CreateInstance<ManagerDirectiveExecutor>(Services, args.ToArray());
    }

    /// <summary>Delivers the directives as pending and runs one directive step.</summary>
    public async Task RunAsync(params ManagerSyncDirective[] directives)
    {
        Api.Pending.Clear();
        Api.Pending.AddRange(directives);
        await Executor().ProcessAsync(Context(), CancellationToken.None);
    }

    public void SetLocalOptIn(bool enabled) => _factory.WithDb(db =>
    {
        var settings = db.ManagerSyncSettings.SingleOrDefault(s => s.Id == ManagerSyncSettings.SingletonId);
        if (settings is null)
        {
            settings = new ManagerSyncSettings();
            db.ManagerSyncSettings.Add(settings);
        }

        settings.DirectivesEnabled = enabled;
        return db.SaveChanges();
    });

    public T Read<T>(Func<DevCraftDbContext, T> read) => _factory.WithDb(read);

    public Feature FeatureOf(Guid id) => Read(db => db.Features.Single(f => f.Id == id));

    public WorkItem WorkItemOf(Guid id) => Read(db => db.WorkItems.Single(w => w.Id == id));

    public List<FeatureLog> LogsOf(Guid featureId) => Read(db => db.FeatureLogs.Where(l => l.FeatureId == featureId).OrderBy(l => l.LogDate).ToList());

    public ManagerDirectiveJournalEntry? Journal(Guid directiveId) =>
        Read(db => db.ManagerDirectiveJournal.SingleOrDefault(j => j.Origin == Origin && j.DirectiveId == directiveId.ToString("D")));

    /// <summary>The final event sent for a directive (the last non-InProgress one).</summary>
    public ManagerSyncDirectiveEvent? Final(Guid directiveId) =>
        Api.EventsFor(directiveId).LastOrDefault(e => e.NewStatus != ManagerSyncDirectiveStatus.InProgress);

    public Guid SeedFeature(FeatureStatus status, string? pullRequestUrl = null, bool openRun = false, bool active = false) => _factory.WithDb(db =>
    {
        var suffix = Guid.NewGuid().ToString("N")[..6];
        var project = new Project { Name = "Dir" + suffix, RemoteRepoUrl = "https://example.test/d" };
        var item = new WorkItem { Name = "Directive item", Number = Random.Shared.Next(100_000, 900_000), Status = WorkItemStatus.InProgress, AutomationLevel = AutomationLevel.None };
        var repo = new Repo { Project = project, RepoGroup = new RepoGroup { Name = "G" + suffix, Path = "/tmp/devcraft-dir-" + suffix }, FolderName = "d" };
        var feature = new Feature { Name = "Directive target " + suffix, Status = status, Project = project, WorkItem = item, Repo = repo, PullRequestUrl = pullRequestUrl, IsActive = active };
        db.Features.Add(feature);
        if (openRun)
        {
            db.AgentRuns.Add(new AgentRun { Kind = AgentRunKind.StepAgent, Feature = feature, Status = status });
        }

        db.SaveChanges();
        return feature.Id;
    });

    public Guid SeedWorkItem(WorkItemStatus status, bool withProject = true, string? initPlan = null, string? error = null, DateTime? errorAt = null) => _factory.WithDb(db =>
    {
        var item = new WorkItem { Name = "Directive WI", Number = Random.Shared.Next(100_000, 900_000), Status = status, AutomationLevel = AutomationLevel.None, InitPlan = initPlan };
        if (error is not null)
        {
            item.SetError(error, errorAt ?? DateTime.UtcNow);
        }

        db.WorkItems.Add(item);
        if (withProject)
        {
            var project = new Project { Name = "DirWI" + Guid.NewGuid().ToString("N")[..6], RemoteRepoUrl = "https://example.test/w" };
            db.WorkItemProjects.Add(new WorkItemProject { WorkItem = item, Project = project, Writes = true });
        }

        db.SaveChanges();
        return item.Id;
    });
}
