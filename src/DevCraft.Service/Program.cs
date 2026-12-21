using System.Text.Json.Serialization;
using DevCraft.Core.Automation;
using DevCraft.Core.Configuration;
using DevCraft.Core.Data;
using DevCraft.Core.Logging;
using DevCraft.Service;
using DevCraft.Service.Announce;
using DevCraft.Service.Endpoints;
using DevCraft.Service.Operations;
using Microsoft.Extensions.FileProviders;

// `devcraft-service mcp`: the DevCraft MCP server on stdin/stdout. Nothing else may write to stdout in this mode.
if (args.Length > 0 && args[0].Equals("mcp", StringComparison.OrdinalIgnoreCase))
{
    return await DevCraft.Core.Mcp.DevCraftMcpServer.RunStdioAsync(args[1..]);
}

var environment = new ServiceEnvironment();
var (mcpCommand, mcpArguments) = DevCraft.Core.Mcp.McpLaunch.Self();
var mcpLaunch = DevCraft.Core.Mcp.McpLaunch.Write(environment.DataFolder, mcpCommand, mcpArguments);
var builder = WebApplication.CreateBuilder(args);
builder.WebHost.ConfigureKestrel(options => options.ListenLocalhost(environment.Config.Api.Port));
builder.Logging.AddFilter("Microsoft", LogLevel.Warning);
builder.Logging.AddFilter("System.Net.Http", LogLevel.Warning);
builder.Services.Configure<Microsoft.AspNetCore.Http.Json.JsonOptions>(options =>
{
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
    options.SerializerOptions.ReferenceHandler = ReferenceHandler.IgnoreCycles;
});
builder.Services.AddCors(options => options.AddDefaultPolicy(policy => policy.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod()));
builder.Services.AddSingleton(environment);
// DevCraft Announce (WI-140 R5.1): every context the service creates captures committed status changes after commit.
builder.Services.AddSingleton<DevCraft.Core.Announce.AnnouncementPublisher>();
builder.Services.AddSingleton<DevCraft.Core.Announce.IAnnouncementSink>(sp => sp.GetRequiredService<DevCraft.Core.Announce.AnnouncementPublisher>());
builder.Services.AddSingleton(sp => new DevCraft.Core.Announce.AnnouncementCaptureInterceptor(
    sp.GetRequiredService<DevCraft.Core.Announce.IAnnouncementSink>(), sp.GetRequiredService<IServiceActivityLog>()));
builder.Services.AddDbContextFactory<DevCraftDbContext>((sp, options) =>
{
    DatabaseInitializer.Configure(options, environment.Config, environment.DataFolder);
    options.AddInterceptors(sp.GetRequiredService<DevCraft.Core.Announce.AnnouncementCaptureInterceptor>());
});
builder.Services.AddSingleton(_ => AutomationOptions.From(environment.Config, environment.DataFolder, environment.Token, environment.Soul));
builder.Services.AddSingleton(_ => new OperatorShell(environment.Config.Shell.Executable));
builder.Services.AddSingleton<IShellRunner>(sp => sp.GetRequiredService<OperatorShell>());
builder.Services.AddSingleton(_ => new ServiceLogWriter(
    Path.Combine(environment.DataFolder, "logs"), () => environment.Config.Logging, secrets: [environment.Token]));
builder.Services.AddSingleton<IServiceActivityLog>(sp => sp.GetRequiredService<ServiceLogWriter>());
builder.Services.AddSingleton<ILogSecretRegistry>(sp => sp.GetRequiredService<ServiceLogWriter>());
builder.Services.AddSingleton<ILoggerProvider>(sp => new ServiceLogLoggerProvider(sp.GetRequiredService<IServiceActivityLog>()));
builder.Services.AddSingleton(_ => SessionPlatform.ProcessTable());
builder.Services.AddSingleton(sp => SessionPlatform.SessionControl(
    sp.GetRequiredService<AutomationOptions>().RunLogFolder,
    sp.GetRequiredService<IProcessTable>(),
    sp.GetRequiredService<AutomationOptions>().StopGrace,
    sp.GetRequiredService<IServiceActivityLog>()));
builder.Services.AddSingleton(sp => new ShellAgentLauncher(
    sp.GetRequiredService<OperatorShell>(),
    new ProcessTerminalOpener(sp.GetRequiredService<OperatorShell>(), () => environment.Config.Terminal.Default, sp.GetRequiredService<IServiceActivityLog>()),
    log: sp.GetRequiredService<IServiceActivityLog>(),
    mcp: mcpLaunch,
    processes: sp.GetRequiredService<IProcessTable>()));
builder.Services.AddSingleton(mcpLaunch);
builder.Services.AddSingleton<IAgentLauncher>(sp => sp.GetRequiredService<ShellAgentLauncher>());
builder.Services.AddSingleton<IAssistLauncher>(sp => new ShellAssistLauncher(sp.GetRequiredService<ShellAgentLauncher>()));
// Open in VS Code / Open in Terminal (WI-143): discovery on every call, detached argument-list launches.
builder.Services.AddSingleton<DevCraft.Core.Launching.IDetachedLauncher, DevCraft.Core.Launching.ProcessDetachedLauncher>();
builder.Services.AddSingleton<DevCraft.Core.Launching.IEditorDiscoverer, DevCraft.Core.Launching.EditorDiscoverer>();
builder.Services.AddSingleton<DevCraft.Core.Launching.ITerminalDiscovery, DevCraft.Core.Launching.SystemTerminalDiscovery>();
builder.Services.AddSingleton<IGitInspector, GitInspector>();
// Remote detection, base resolution and the local merge for repositories with no remote (WI-143 R6, R10).
builder.Services.AddSingleton<DevCraft.Core.Git.ILocalGit>(_ => new DevCraft.Core.Git.LocalGit());
builder.Services.AddSingleton<DevCraft.Core.Library.ILibraryRepoFetcher>(sp => new DevCraft.Core.Library.GitHubLibraryFetcher(sp.GetRequiredService<IShellRunner>()));
builder.Services.AddSingleton<PullRequestService>();
builder.Services.AddSingleton<ReviewFolders>();
builder.Services.AddSingleton(sp => new ValidationCommandRunner(
    sp.GetRequiredService<IShellRunner>(),
    sp.GetRequiredService<Microsoft.EntityFrameworkCore.IDbContextFactory<DevCraftDbContext>>().CreateDbContext,
    sp.GetRequiredService<AutomationOptions>(), DevCraft.Core.SystemClock.Instance, sp.GetRequiredService<IServiceActivityLog>()));
builder.Services.AddSingleton<EventHub>();
builder.Services.AddSingleton<DevCraft.Core.Workflow.AutoMerge.IAutoMergeSwitch>(_ => new ServiceAutoMergeSwitch(environment));
builder.Services.AddAnnounce(environment);
builder.Services.AddSingleton<TickCoordinator>();
builder.Services.Configure<HostOptions>(options => options.ShutdownTimeout = ServiceShutdown.HostTimeout);
builder.Services.AddSingleton<RunEndpoints.Reporter>();
builder.Services.AddSingleton<OperationRunner>();
builder.Services.AddSingleton<FeatureOperations>();
builder.Services.AddSingleton<WorkItemOperations>();
builder.Services.AddSingleton<AutoMergeViews>();
builder.Services.AddHttpClient("trello", client => client.Timeout = TimeSpan.FromSeconds(30));
builder.Services.AddManagerSyncApi();
builder.Services.AddSingleton(_ => DevCraft.Core.Secrets.SecretStores.ForCurrentPlatform());
builder.Services.AddSingleton<DevCraft.Core.Watchers.ITrelloApiFactory>(sp =>
    new DevCraft.Core.Watchers.TrelloHttpApiFactory(() => sp.GetRequiredService<IHttpClientFactory>().CreateClient("trello")));
builder.Services.AddSingleton(sp => new DevCraft.Core.Watchers.TrelloConnection(
    sp.GetRequiredService<DevCraft.Core.Secrets.ISecretStore>(), sp.GetRequiredService<DevCraft.Core.Watchers.ITrelloApiFactory>(), DevCraft.Core.SystemClock.Instance));
builder.Services.AddSingleton<TrelloWatcherMonitor>();
builder.Services.AddSingleton<DevCraft.Core.IClock>(DevCraft.Core.SystemClock.Instance);
builder.Services.AddSingleton(_ => new DevCraft.Core.ManagerSync.ManagerErrorRedactor(
    Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), environment.DataFolder));
builder.Services.AddSingleton<DevCraft.Core.ManagerSync.ManagerOriginChange>();
builder.Services.AddSingleton<DevCraft.Core.ManagerSync.ManagerSyncSettingsStore>();
builder.Services.AddSingleton<DevCraft.Core.ManagerSync.ManagerSyncStatusReader>();
builder.Services.AddManagerSyncConnection();
builder.Services.AddManagerSyncEngine();
// After the sync engine: it replaces the no-op directive processor with the executor (WI-128 Phase 10).
builder.Services.AddManagerDirectives();
builder.Services.AddSingleton<IApiPortCheck>(_ => new ApiPortCheck());
builder.Services.AddHostedService<LoopService>();
builder.Services.AddHostedService<TrelloWatcherService>();
builder.Services.AddHostedService<FirstRunService>();

var app = builder.Build();

// A held port ends the start before the database is opened, backed up or upgraded (WI-160 R15).
var portHeld = new PortHeldReport(environment.Config.Api.Port, Console.Error, app.Services.GetRequiredService<IServiceActivityLog>());
if (app.Services.GetRequiredService<IApiPortCheck>().IsHeld(environment.Config.Api.Port))
{
    return portHeld.Write();
}

using (var scope = app.Services.CreateScope())
{
    var factory = scope.ServiceProvider.GetRequiredService<Microsoft.EntityFrameworkCore.IDbContextFactory<DevCraftDbContext>>();
    using var db = factory.CreateDbContext();
    // A failed upgrade is logged once and the service exits 1 (the OS service manager decides whether to restart).
    if (DatabaseStartup.Initialize(db, Console.Error, app.Services.GetRequiredService<IServiceActivityLog>()) != 0)
    {
        return 1;
    }
}

var launcher = app.Services.GetRequiredService<ShellAgentLauncher>();
var coordinator = app.Services.GetRequiredService<TickCoordinator>();
launcher.Exited += _ => coordinator.Trigger();
launcher.WaitMarked += _ => coordinator.Trigger();
// Every stop (systemd, launchd, the Windows service manager, Ctrl+C, POST /api/service/stop) stops the agent sessions
// DevCraft owns before the process exits (Spec R6.1). The callback blocks the shutdown until it returns.
app.Lifetime.ApplicationStopping.Register(() => coordinator.StopForShutdownAsync(ServiceShutdown.Budget).GetAwaiter().GetResult());
// Nothing from history or start-up is spoken: announcements start with the running service (WI-140 R5.6).
app.Lifetime.ApplicationStarted.Register(() => app.Services.GetRequiredService<DevCraft.Core.Announce.AnnouncementPublisher>().Start());

app.UseCors();
// Changes made through the API are the operator's unless a narrower scope says otherwise (WI-140 R5.2, Analysis A6).
app.Use(async (context, next) =>
{
    using (DevCraft.Core.Announce.ChangeScope.Enter(new DevCraft.Core.Announce.ChangeScope(DevCraft.Core.Announce.AnnounceOrigin.Operator)))
    {
        await next(context);
    }
});
// API data changes all the time (statuses, runs); the UI must never get a cached copy.
app.Use(async (context, next) =>
{
    if (context.Request.Path.StartsWithSegments("/api"))
    {
        context.Response.OnStarting(() =>
        {
            context.Response.Headers.CacheControl = "no-store";
            return Task.CompletedTask;
        });
    }

    await next(context);
});
app.UseMiddleware<TokenAuthMiddleware>();
app.UseMiddleware<MutationLogMiddleware>();
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(environment.ImagesFolder),
    RequestPath = "/files/images",
});

app.MapGet("/api/health", (ServiceEnvironment env) => Results.Ok(new
{
    status = "running",
    version = System.Reflection.CustomAttributeExtensions.GetCustomAttribute<System.Reflection.AssemblyInformationalVersionAttribute>(typeof(Program).Assembly)?.InformationalVersion,
    dataFolder = env.DataFolder,
    appConfig = env.AppConfigPath,
}));
app.MapGet("/api/events", (HttpContext context, EventHub events, IHostApplicationLifetime lifetime) => events.StreamAsync(context, lifetime.ApplicationStopping));
app.MapGet("/api/settings", (ServiceEnvironment env) => Results.Ok(env.Config));
ServiceLogEndpoints.Map(app);
AnnounceEndpoints.Map(app);
var endpointSources = ((IEndpointRouteBuilder)app).DataSources;
app.MapPut("/api/settings", (AppConfig config, ServiceEnvironment env, IServiceActivityLog log, DevCraft.Core.Speech.SpeechQueue speech, EventHub events,
    DevCraft.Core.Launching.IEditorDiscoverer editors) =>
{
    // A new terminal choice must be one this computer has; nothing is saved otherwise (TASK-033). Folder support is
    // not a save condition: the choice also drives agent terminals (WI-143 R1.4).
    var terminalError = TerminalChoice.Validate(env.Config.Terminal.Default, config.Terminal.Default,
        TerminalCatalog.Discover(TerminalCommand.Current, TerminalProbe.System()));
    if (terminalError is not null)
    {
        return Results.BadRequest(new { error = terminalError });
    }

    // A new VS Code choice must be an install found now; its path is kept to report it if it disappears (WI-143 R1.6).
    AppConfigStore.Normalize(config);
    var previousEditor = env.Config.Editor.VsCode;
    var chosenEditor = config.Editor.VsCode.Id?.Trim() ?? "";
    if (chosenEditor != previousEditor.Id)
    {
        var installs = editors.Discover();
        var editorError = DevCraft.Core.Launching.EditorChoice.Validate(previousEditor.Id, chosenEditor, installs);
        if (editorError is not null)
        {
            return Results.BadRequest(new { error = editorError });
        }

        config.Editor.VsCode.Id = chosenEditor;
        config.Editor.VsCode.Path = installs.FirstOrDefault(i => i.Id == chosenEditor)?.Path ?? "";
    }
    else
    {
        config.Editor.VsCode.Path = previousEditor.Path;
    }

    // The Announce toggle, the editor and the terminal apply live; every other change still needs a restart (WI-140 R9.1, WI-143 D11).
    // The automatic merge switch has its own endpoint: a general save keeps the stored value (WI-145 R3).
    var before = env.Config;
    config.Automation.AutoMergeEnabled = before.Automation.AutoMergeEnabled;
    var restartRequired = AppConfigChanges.RestartRequired(before, config);
    var announceChanged = before.Announce.Enabled != config.Announce.Enabled;
    env.SaveConfig(config);
    speech.SetEnabled(config.Announce.Enabled);
    if (announceChanged)
    {
        events.Publish(AnnounceServices.EventKind);
    }

    AssistEndpoints.WriteApiReference(endpointSources, env, log);
    return Results.Ok(new { ok = true, restartRequired });
});
app.MapGet("/api/terminals", (ServiceEnvironment env) =>
{
    // The terminals this platform supports, which are installed, and the operator's choice (R12, TASK-043), and which
    // can open a folder for Open in Terminal (WI-143 R1.3, appended).
    var platform = TerminalCommand.Current;
    var discovered = TerminalCatalog.Discover(platform, TerminalProbe.System());
    return Results.Ok(new
    {
        platform = platform.ToString(),
        @default = TerminalCatalog.PlatformDefault(platform, discovered),
        selected = env.Config.Terminal.Default ?? "",
        terminals = discovered.Select(t => new
        {
            id = t.Entry.Id, name = t.Entry.Name, available = t.Available, close = t.Entry.Close.ToString(),
            folderSupported = t.Entry.FolderSupported, message = t.Entry.FolderReason,
        }),
    });
});
app.MapPost("/api/service/stop", (HttpContext context, IHostApplicationLifetime lifetime) =>
{
    // The stop starts once the 202 is sent, so the caller always gets its answer (TASK-063).
    context.Response.OnCompleted(() =>
    {
        lifetime.StopApplication();
        return Task.CompletedTask;
    });
    return Results.Accepted(value: new { stopping = true });
});
app.MapPost("/api/loop/tick", async (TickCoordinator tick) => Results.Ok(await tick.TickAsync(false, CancellationToken.None)));

RunEndpoints.Map(app);
ValidationEndpoints.Map(app);
FeatureEndpoints.Map(app);
RetrievalEndpoints.Map(app);
WorkItemEndpoints.Map(app);
CatalogEndpoints.Map(app);
AutoMergeEndpoints.Map(app);
SyncWithoutRemoteEndpoints.Map(app);
TrelloEndpoints.Map(app);
AssistEndpoints.Map(app);
LaunchEndpoints.Map(app);
ManagerEndpoints.Map(app);

// The API reference agents read (R2.7): once every endpoint is mapped, and again on each settings save.
AssistEndpoints.WriteApiReference(endpointSources, environment, app.Services.GetRequiredService<IServiceActivityLog>());

return ServiceRun.Run(() => app.Run(), portHeld);

public partial class Program;
