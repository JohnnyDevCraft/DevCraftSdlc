using System.Collections.Concurrent;
using DevCraft.Core;
using DevCraft.Core.Automation;
using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using DevCraft.Core.Watchers;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Service;

public sealed record WatcherStatus(DateTime? LastRun, int LastImported, int TotalImported, string? LastError);

/// <summary>Polls the Trello watchers stored in the database and keeps their last status (WI-13, WI-18).</summary>
public sealed class TrelloWatcherMonitor(
    IDbContextFactory<DevCraftDbContext> dbFactory,
    TrelloConnection connection,
    TickCoordinator coordinator,
    EventHub events,
    ILogger<TrelloWatcherMonitor> logger)
{
    private readonly ConcurrentDictionary<Guid, WatcherStatus> _status = new();
    private readonly SemaphoreSlim _gate = new(1, 1);

    public WatcherStatus? StatusOf(Guid watcherId) => _status.GetValueOrDefault(watcherId);

    public void Forget(Guid watcherId) => _status.TryRemove(watcherId, out _);

    public async Task<bool> AnyAsync(CancellationToken cancellationToken)
    {
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        return await db.TrelloWatchers.AnyAsync(cancellationToken);
    }

    /// <summary>Polls every watcher that is due, or every watcher when <paramref name="force"/> is set.</summary>
    public async Task PollAsync(bool force, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
            db.ChangeScope = new Core.Announce.ChangeScope(Core.Announce.AnnounceOrigin.Tracker); // WI-140 R5.2
            var now = DateTime.UtcNow;
            var due = (await db.TrelloWatchers.AsNoTracking().ToListAsync(cancellationToken))
                .Where(w => force
                            || _status.GetValueOrDefault(w.Id)?.LastRun is not DateTime last
                            || now - last >= TimeSpan.FromSeconds(Math.Max(TrelloWatcher.MinimumIntervalSeconds, w.IntervalSeconds)))
                .ToList();
            if (due.Count == 0)
            {
                return;
            }

            ITrelloApi? api = null;
            string? connectionError = null;
            try
            {
                api = connection.Api();
                connectionError = api is null ? "DevCraft is not connected to Trello. Add a watcher to connect again." : null;
            }
            catch (Core.Secrets.SecretStoreException exception)
            {
                connectionError = exception.Message;
            }

            var imported = 0;
            foreach (var watcher in due)
            {
                var result = api is null
                    ? new TrelloPollResult(0, 0, connectionError)
                    : await new TrelloCardImporter(db, SystemClock.Instance).PollAsync(watcher, api, cancellationToken);
                imported += result.Imported;
                var previous = _status.GetValueOrDefault(watcher.Id);
                _status[watcher.Id] = new WatcherStatus(DateTime.UtcNow, result.Imported, (previous?.TotalImported ?? 0) + result.Imported, result.Error);
                if (result.Error is not null)
                {
                    logger.LogWarning("Trello watcher {Board} / {List}: {Error}", watcher.BoardName, watcher.IntakeListName, result.Error);
                }
            }

            events.Publish("watcher");
            if (imported > 0)
            {
                events.Publish("workitem");
                coordinator.Trigger();
            }
        }
        finally
        {
            _gate.Release();
        }
    }
}

/// <summary>Runs the Trello watchers on their intervals.</summary>
public sealed class TrelloWatcherService(TrelloWatcherMonitor monitor) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (Environment.GetEnvironmentVariable("DEVCRAFT_DISABLE_LOOP") == "1")
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (await monitor.AnyAsync(stoppingToken))
                {
                    await monitor.PollAsync(force: false, stoppingToken);
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // One bad poll must not stop the watcher service; the next pass tries again.
            }

            await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
        }
    }
}

/// <summary>
/// On first start, scans for agent systems when there are none (AG-8), fills the WorkItem Init agent setting, and seeds
/// the default workflow and review agents (AG-10).
/// </summary>
public sealed class FirstRunService(
    IDbContextFactory<DevCraftDbContext> dbFactory,
    IShellRunner shell,
    ServiceEnvironment environment,
    AutomationOptions options,
    ILogger<FirstRunService> logger,
    DevCraft.Core.Logging.IServiceActivityLog log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (Environment.GetEnvironmentVariable("DEVCRAFT_DISABLE_LOOP") == "1")
        {
            return;
        }

        try
        {
            await using var db = await dbFactory.CreateDbContextAsync(stoppingToken);
            if (!await db.AgentSystems.AnyAsync(stoppingToken))
            {
                var result = await new AgentSystemScanner(db, shell).ScanAsync(environment.DataFolder, stoppingToken);
                DevCraft.Core.Logging.ServiceActivityLogExtensions.Log(log, result.Found.Count == 0 ? LogLevel.Warning : LogLevel.Information, "Agents", "first-run-scan",
                    $"First start agent scan. Found: {(result.Found.Count == 0 ? "none" : string.Join(", ", result.Found))}. Missing: {(result.Missing.Count == 0 ? "none" : string.Join(", ", result.Missing))}.");
            }

            var version = System.Reflection.CustomAttributeExtensions
                .GetCustomAttribute<System.Reflection.AssemblyInformationalVersionAttribute>(typeof(FirstRunService).Assembly)?.InformationalVersion ?? "unknown";
            DevCraft.Core.Library.BundledLibraryImport.Run(db, DevCraft.Core.Library.V1LibraryImporter.DefaultProfileFolder(), version, log);

            Endpoints.BuiltInDefaults.Apply(db, environment, options);
            var seeded = DefaultAgentSeeder.Seed(db, options.BuiltInAgents);
            if (seeded > 0)
            {
                logger.LogWarning("Created {Count} default agents.", seeded);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError(exception, "First-start setup failed.");
        }
    }
}
