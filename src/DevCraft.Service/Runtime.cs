using System.Security.Cryptography;
using System.Text;
using System.Threading.Channels;
using DevCraft.Core;
using DevCraft.Core.Automation;
using DevCraft.Core.Data;
using DevCraft.Core.Logging;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Service;

/// <summary>Requires the bearer token on every <c>/api</c> call except health (RT-11).</summary>
public sealed class TokenAuthMiddleware(RequestDelegate next, ServiceEnvironment environment)
{
    public async Task InvokeAsync(HttpContext context)
    {
        var path = context.Request.Path;
        var protectedPath = (path.StartsWithSegments("/api") && !path.StartsWithSegments("/api/health"))
                            || path.StartsWithSegments("/files");
        if (!protectedPath || HttpMethods.IsOptions(context.Request.Method) || Authorized(context))
        {
            await next(context);
            return;
        }

        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        await context.Response.WriteAsJsonAsync(new { error = "A bearer token is required." });
    }

    private bool Authorized(HttpContext context)
    {
        string? supplied = null;
        var header = context.Request.Headers.Authorization.ToString();
        if (header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            supplied = header["Bearer ".Length..].Trim();
        }
        else if (context.Request.Query.TryGetValue("access_token", out var query))
        {
            supplied = query.ToString();
        }

        return supplied is not null
               && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(supplied), Encoding.UTF8.GetBytes(environment.Token));
    }
}

/// <summary>Broadcasts change notifications to Server-Sent Events subscribers (UI-10).</summary>
public sealed class EventHub
{
    private readonly List<Channel<string>> _subscribers = [];
    private readonly Lock _gate = new();

    public void Publish(string kind, object? id = null)
    {
        var message = System.Text.Json.JsonSerializer.Serialize(new { kind, id, at = DateTime.UtcNow });
        lock (_gate)
        {
            foreach (var subscriber in _subscribers)
            {
                subscriber.Writer.TryWrite(message);
            }
        }
    }

    public async Task StreamAsync(HttpContext context, CancellationToken cancellationToken)
    {
        var channel = Channel.CreateBounded<string>(new BoundedChannelOptions(100) { FullMode = BoundedChannelFullMode.DropOldest });
        lock (_gate)
        {
            _subscribers.Add(channel);
        }

        try
        {
            context.Response.Headers.ContentType = "text/event-stream";
            context.Response.Headers.CacheControl = "no-cache";
            await context.Response.WriteAsync(": connected\n\n", cancellationToken);
            await context.Response.Body.FlushAsync(cancellationToken);
            while (!cancellationToken.IsCancellationRequested)
            {
                var read = channel.Reader.ReadAsync(cancellationToken).AsTask();
                var completed = await Task.WhenAny(read, Task.Delay(TimeSpan.FromSeconds(25), cancellationToken));
                var line = completed == read ? $"data: {await read}\n\n" : ": keep-alive\n\n";
                await context.Response.WriteAsync(line, cancellationToken);
                await context.Response.Body.FlushAsync(cancellationToken);
            }
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            lock (_gate)
            {
                _subscribers.Remove(channel);
            }
        }
    }
}

/// <summary>Runs one automation pass at a time and keeps the last report for the board.</summary>
public sealed class TickCoordinator(
    IDbContextFactory<DevCraftDbContext> dbFactory,
    AutomationOptions options,
    IAgentLauncher launcher,
    ISessionControl sessions,
    IGitInspector git,
    PullRequestService pullRequests,
    EventHub events,
    ILogger<TickCoordinator> logger,
    IServiceActivityLog log,
    IShellRunner shell,
    Core.Git.ILocalGit localGit)
{
    /// <summary>The fewest minutes between automatic agent rescans when the built-in agent does not resolve (TASK-018).</summary>
    public static readonly TimeSpan RescanInterval = TimeSpan.FromMinutes(10);

    private DateTime _lastRescan = DateTime.MinValue;

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Channel<bool> _requests = Channel.CreateBounded<bool>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite });

    public TickReport? LastReport { get; private set; }

    public ChannelReader<bool> Requests => _requests.Reader;

    /// <summary>Asks the loop to run soon (after an operator action or an agent exit).</summary>
    public void Trigger() => _requests.Writer.TryWrite(true);

    public async Task<TickReport?> TickAsync(bool startup, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
            // The loop's changes are Automation, even when an API call asked for the pass (WI-140 R5.2).
            db.ChangeScope = new Core.Announce.ChangeScope(Core.Announce.AnnounceOrigin.Automation);
            var engine = new AutomationEngine(db, options, SystemClock.Instance, launcher, sessions, git, pullRequests, new AgentPromptBuilder(options), log, localGit);
            var report = await engine.TickAsync(startup, cancellationToken);
            log.Log(report.LogLevel, "Automation", "tick", report.Summary());
            if (report.RescanAgents && DateTime.UtcNow - _lastRescan >= RescanInterval)
            {
                _lastRescan = DateTime.UtcNow;
                var scan = await new AgentSystemScanner(db, shell).ScanAsync(options.DataFolder, cancellationToken);
                log.Log(LogLevel.Warning, "Agents", "rescan",
                    $"Rescanned agent systems because the built-in agent did not resolve. Found: {Join(scan.Found)}. Missing: {Join(scan.Missing)}.");
            }

            LastReport = report;
            DevCraft.Core.Git.RemoteDisplayCache.Shared.Invalidate();
            if (report.WakeAfter is { } wake)
            {
                _ = WakeAfterAsync(wake);
            }

            events.Publish("tick");
            return LastReport;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError(exception, "Automation pass failed.");
            return null;
        }
        finally
        {
            _gate.Release();
        }
    }

    private CancellationTokenSource? _wake;

    /// <summary>One replaceable wake timer (code review #5): a newer wake cancels the one before it.</summary>
    private async Task WakeAfterAsync(TimeSpan wake)
    {
        var current = new CancellationTokenSource();
        var previous = Interlocked.Exchange(ref _wake, current);
        previous?.Cancel();
        try
        {
            await Task.Delay(wake, current.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        finally
        {
            // Not disposed: another wake may still cancel it, and a CancellationTokenSource without a timer holds nothing.
            Interlocked.CompareExchange(ref _wake, null, current);
        }

        Trigger();
    }

    /// <summary>
    /// The service is stopping (Spec R6.1, TASK-062): refuses new launches at once, waits for the loop lock no longer than
    /// the budget minus the force reserve, then stops every owned session and releases its run with whatever grace still
    /// fits before the deadline (code review #1). Returns false when the lock did not come free in time; the startup
    /// reconcile then settles those runs.
    /// </summary>
    public async Task<bool> StopForShutdownAsync(TimeSpan budget)
    {
        options.Stopping = true;
        var deadline = DateTime.UtcNow + budget;
        using var timeout = new CancellationTokenSource(ServiceShutdown.LockWait(budget));
        try
        {
            await _gate.WaitAsync(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            log.Log(LogLevel.Warning, "Automation", "shutdown", $"The service stopped before the automation loop came free within {ServiceShutdown.LockWait(budget).TotalSeconds:0} s; open runs are settled at the next start.");
            return false;
        }

        try
        {
            await using var db = await dbFactory.CreateDbContextAsync(CancellationToken.None);
            var engine = new AutomationEngine(db, options, SystemClock.Instance, launcher, sessions, git, pullRequests, new AgentPromptBuilder(options), log, localGit);
            engine.StopForShutdown(ServiceShutdown.GraceLeft(deadline - DateTime.UtcNow, options.StopGrace));
            log.Log(LogLevel.Information, "Automation", "shutdown", "Service stopping: agent sessions stopped and their runs released.");
            return true;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Stopping agent sessions for the service stop failed.");
            return false;
        }
        finally
        {
            _gate.Release();
        }
    }

    private static string Join(IReadOnlyCollection<string> names) => names.Count == 0 ? "none" : string.Join(", ", names);

    /// <summary>Runs work that needs the engine (import, cancel) under the same lock as the loop.</summary>
    public async Task<T> WithEngineAsync<T>(Func<AutomationEngine, DevCraftDbContext, T> action, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
            var engine = new AutomationEngine(db, options, SystemClock.Instance, launcher, sessions, git, pullRequests, new AgentPromptBuilder(options), log, localGit);
            return action(engine, db);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// The awaitable form of <see cref="WithEngineAsync{T}(Func{AutomationEngine, DevCraftDbContext, T}, CancellationToken)"/>,
    /// for work that commits a transaction under the lock. The lock is not re-entrant: never call this from inside it (WI-128 A6).
    /// </summary>
    public async Task<T> WithEngineAsync<T>(Func<AutomationEngine, DevCraftDbContext, Task<T>> action, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
            var engine = new AutomationEngine(db, options, SystemClock.Instance, launcher, sessions, git, pullRequests, new AgentPromptBuilder(options), log, localGit);
            return await action(engine, db);
        }
        finally
        {
            _gate.Release();
        }
    }
}

/// <summary>Writes every API change (POST, PUT, PATCH, DELETE) with its status and duration to the service log (TASK-014).</summary>
public sealed class MutationLogMiddleware(RequestDelegate next, IServiceActivityLog log)
{
    public async Task InvokeAsync(HttpContext context)
    {
        var method = context.Request.Method;
        if (HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method)
            || !context.Request.Path.StartsWithSegments("/api"))
        {
            await next(context);
            return;
        }

        var label = $"{method} {context.Request.Path}";
        using var scope = log.Begin("Api", method.ToLowerInvariant(), label);
        try
        {
            await next(context);
            var status = context.Response.StatusCode;
            scope.Complete($"{label} -> {status}", status >= 500 ? LogLevel.Error : status >= 400 ? LogLevel.Warning : LogLevel.Information);
        }
        catch (Exception exception)
        {
            scope.Fail(exception, $"{label} failed: {exception.Message}");
            throw;
        }
    }
}

/// <summary>The one-minute automation loop (AU-1), also woken by <see cref="TickCoordinator.Trigger"/>.</summary>
public sealed class LoopService(TickCoordinator coordinator, ServiceEnvironment environment) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (Environment.GetEnvironmentVariable("DEVCRAFT_DISABLE_LOOP") == "1")
        {
            return;
        }

        var startup = true;
        var interval = TimeSpan.FromSeconds(Math.Max(5, environment.Config.Automation.LoopIntervalSeconds));
        while (!stoppingToken.IsCancellationRequested)
        {
            await coordinator.TickAsync(startup, stoppingToken);
            startup = false;
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
            timeout.CancelAfter(interval);
            try
            {
                await coordinator.Requests.ReadAsync(timeout.Token);
                await Task.Delay(TimeSpan.FromMilliseconds(500), stoppingToken);
            }
            catch (OperationCanceledException) when (!stoppingToken.IsCancellationRequested)
            {
            }
        }
    }
}
