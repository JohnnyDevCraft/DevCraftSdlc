using System.Text.Json.Serialization;
using DevCraft.Core.Automation;
using DevCraft.Core.Configuration;
using DevCraft.Core.Data;
using DevCraft.Service;
using DevCraft.Service.Endpoints;
using Microsoft.Extensions.FileProviders;

var environment = new ServiceEnvironment();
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
builder.Services.AddDbContextFactory<DevCraftDbContext>(options =>
    DatabaseInitializer.Configure(options, environment.Config, environment.DataFolder));
builder.Services.AddSingleton(_ => AutomationOptions.From(environment.Config, environment.DataFolder, environment.Token, environment.Soul));
builder.Services.AddSingleton(_ => new OperatorShell(environment.Config.Shell.Executable));
builder.Services.AddSingleton<IShellRunner>(sp => sp.GetRequiredService<OperatorShell>());
builder.Services.AddSingleton<ShellAgentLauncher>();
builder.Services.AddSingleton<IAgentLauncher>(sp => sp.GetRequiredService<ShellAgentLauncher>());
builder.Services.AddSingleton<IGitInspector, GitInspector>();
builder.Services.AddSingleton<PullRequestService>();
builder.Services.AddSingleton<EventHub>();
builder.Services.AddSingleton<TickCoordinator>();
builder.Services.AddSingleton<RunEndpoints.Reporter>();
builder.Services.AddSingleton<FeatureEndpoints.Actions>();
builder.Services.AddHttpClient("trello", client => client.Timeout = TimeSpan.FromSeconds(30));
builder.Services.AddSingleton<TrelloWatcherMonitor>();
builder.Services.AddHostedService<LoopService>();
builder.Services.AddHostedService<TrelloWatcherService>();
builder.Services.AddHostedService<FirstRunService>();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var factory = scope.ServiceProvider.GetRequiredService<Microsoft.EntityFrameworkCore.IDbContextFactory<DevCraftDbContext>>();
    using var db = factory.CreateDbContext();
    DatabaseInitializer.Initialize(db);
}

var launcher = app.Services.GetRequiredService<ShellAgentLauncher>();
var coordinator = app.Services.GetRequiredService<TickCoordinator>();
launcher.Exited += _ => coordinator.Trigger();

app.UseCors();
app.UseMiddleware<TokenAuthMiddleware>();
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
app.MapGet("/api/events", (HttpContext context, EventHub events) => events.StreamAsync(context, context.RequestAborted));
app.MapGet("/api/settings", (ServiceEnvironment env) => Results.Ok(env.Config));
app.MapPut("/api/settings", (AppConfig config, ServiceEnvironment env) =>
{
    env.SaveConfig(config);
    return Results.Ok(new { ok = true, restartRequired = true });
});
app.MapGet("/api/watchers/trello", (TrelloWatcherMonitor monitor) => Results.Ok(monitor.Status()));
app.MapPost("/api/watchers/trello/poll", async (TrelloWatcherMonitor monitor) => Results.Ok(await monitor.PollAsync(force: true, CancellationToken.None)));
app.MapPost("/api/loop/tick", async (TickCoordinator tick) => Results.Ok(await tick.TickAsync(false, CancellationToken.None)));

RunEndpoints.Map(app);
FeatureEndpoints.Map(app);
WorkItemEndpoints.Map(app);
CatalogEndpoints.Map(app);

app.Run();

public partial class Program;
