using System.Collections.Concurrent;
using DevCraft.Core;
using DevCraft.Core.Automation;
using DevCraft.Core.Configuration;
using DevCraft.Core.Data;
using DevCraft.Core.Watchers;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Service;

public sealed record WatcherStatus(string Name, bool Enabled, DateTime? LastRun, int LastImported, int TotalImported, string? LastError);

/// <summary>Polls the configured Trello watchers and keeps their last status (WI-13).</summary>
public sealed class TrelloWatcherMonitor(
    ServiceEnvironment environment,
    IDbContextFactory<DevCraftDbContext> dbFactory,
    IShellRunner shell,
    IHttpClientFactory httpFactory,
    TickCoordinator coordinator,
    EventHub events,
    ILogger<TrelloWatcherMonitor> logger)
{
    private readonly ConcurrentDictionary<string, WatcherStatus> _status = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim _gate = new(1, 1);

    public IReadOnlyList<WatcherStatus> Status() =>
        environment.Config.TrelloWatchers
            .Select(w => _status.TryGetValue(Key(w), out var status)
                ? status with { Enabled = w.Enabled }
                : new WatcherStatus(Key(w), w.Enabled, null, 0, 0, null))
            .ToList();

    /// <summary>Polls every enabled watcher that is due, or all enabled watchers when <paramref name="force"/> is set.</summary>
    public async Task<IReadOnlyList<WatcherStatus>> PollAsync(bool force, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var imported = 0;
            foreach (var settings in environment.Config.TrelloWatchers.Where(w => w.Enabled))
            {
                var key = Key(settings);
                _status.TryGetValue(key, out var previous);
                var due = previous?.LastRun is not DateTime last
                          || DateTime.UtcNow - last >= TimeSpan.FromSeconds(Math.Max(15, settings.IntervalSeconds));
                if (!force && !due)
                {
                    continue;
                }

                var result = await PollOneAsync(settings, cancellationToken);
                imported += result.Imported;
                _status[key] = new WatcherStatus(key, true, DateTime.UtcNow, result.Imported, (previous?.TotalImported ?? 0) + result.Imported, result.Error);
                if (result.Error is not null)
                {
                    logger.LogWarning("Trello watcher {Watcher}: {Error}", key, result.Error);
                }
            }

            if (imported > 0)
            {
                events.Publish("workitem");
                coordinator.Trigger();
            }

            return Status();
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<TrelloPollResult> PollOneAsync(TrelloWatcherSettings settings, CancellationToken cancellationToken)
    {
        var (key, token) = await TrelloCredentials.ResolveAsync(settings, shell, environment.DataFolder, cancellationToken);
        if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(token))
        {
            return new TrelloPollResult(0, 0,
                $"Set {settings.ApiKeyVariable} and {settings.TokenVariable} in your shell profile; DevCraft reads them from there and does not store them.");
        }

        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        var api = new TrelloHttpApi(httpFactory.CreateClient("trello"), key, token);
        return await new TrelloWatcher(db, SystemClock.Instance).PollAsync(settings, api, cancellationToken);
    }

    private static string Key(TrelloWatcherSettings settings) =>
        string.IsNullOrWhiteSpace(settings.Name) ? $"{settings.Board} / {settings.SourceList}" : settings.Name;
}

/// <summary>Runs the Trello watchers on their intervals.</summary>
public sealed class TrelloWatcherService(TrelloWatcherMonitor monitor, ServiceEnvironment environment) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (Environment.GetEnvironmentVariable("DEVCRAFT_DISABLE_LOOP") == "1")
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            if (environment.Config.TrelloWatchers.Any(w => w.Enabled))
            {
                await monitor.PollAsync(force: false, stoppingToken);
            }

            await Task.Delay(TimeSpan.FromSeconds(15), stoppingToken);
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
    ILogger<FirstRunService> logger) : BackgroundService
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
                logger.LogWarning("First start: found agent systems {Found}.", string.Join(", ", result.Found));
            }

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
