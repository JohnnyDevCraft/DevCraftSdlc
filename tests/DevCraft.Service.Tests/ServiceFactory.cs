using System.Net.Http.Headers;
using DevCraft.Core.Data;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace DevCraft.Service.Tests;

/// <summary>
/// The real service in memory on a temp SQLite database. Shared with the CLI integration tests, which reference this
/// project (Beta 12 TASK-018).
/// </summary>
public class ServiceFactory : WebApplicationFactory<Program>
{
    public ServiceFactory()
        : this(Path.Combine(Path.GetTempPath(), "devcraft-service-" + Guid.NewGuid().ToString("N")), ownsRoot: true)
    {
    }

    /// <summary>
    /// A service over an existing root, kept when this factory is disposed, so a second factory on the same root is a
    /// restart of the same installation (WI-143 TEST-015).
    /// </summary>
    protected ServiceFactory(string root, bool ownsRoot)
    {
        Root = root;
        _ownsRoot = ownsRoot;
        Directory.CreateDirectory(Root);
        if (!File.Exists(Path.Combine(Root, "AppConfig.json")))
        {
            File.WriteAllText(Path.Combine(Root, "AppConfig.json"), "{ \"DataFolder\": \"" + Path.Combine(Root, "data").Replace("\\", "\\\\") + "\" }");
        }

        Environment.SetEnvironmentVariable("DEVCRAFT_APPCONFIG", Path.Combine(Root, "AppConfig.json"));
        Environment.SetEnvironmentVariable("DEVCRAFT_DISABLE_LOOP", "1");
        Directory.CreateDirectory(Path.Combine(Root, "profile", ".DevCraft", "skills"));
        File.WriteAllText(Path.Combine(Root, "profile", ".DevCraft", "skills", "Review.md"), "# Review skill");
        File.WriteAllText(Path.Combine(Root, "profile", ".DevCraft", "configure.json"),
            "{ \"Skills\": [ { \"Slug\": \"review\", \"Name\": \"Review\", \"Path\": \"skills/Review.md\" } ] }");
        Environment.SetEnvironmentVariable("DEVCRAFT_PROFILE_HOME", Path.Combine(Root, "profile"));
    }

    private readonly bool _ownsRoot;

    public string Root { get; }

    public TestSecretStore Secrets { get; } = new();

    public TestTrelloApi Trello { get; } = new();

    /// <summary>AI Assistance launches are recorded, never opened in a real terminal.</summary>
    public RecordingAssistLauncher Assist { get; } = new();

    /// <summary>Agent runs are recorded, never opened in a real terminal; the recorder is also the session control.</summary>
    public RecordingAgentLauncher Launcher { get; } = new();

    /// <summary>DevCraft Announce speaks through this recorder; no test starts a real speech process (WI-140 R7.6).</summary>
    public Announce.TestSpeechBackend Speech { get; } = new();

    /// <summary>Open in VS Code and Open in Terminal are recorded, never started (WI-143).</summary>
    public RecordingDetachedLauncher Launches { get; } = new();

    public ScriptedEditorDiscoverer Editors { get; } = new();

    public ScriptedTerminalDiscovery Terminals { get; } = new();

    /// <summary>Never the real keychain or Trello in tests.</summary>
    protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
    {
        builder.ConfigureServices(services =>
        {
            services.AddSingleton<DevCraft.Core.Secrets.ISecretStore>(Secrets);
            services.AddSingleton<DevCraft.Core.Watchers.ITrelloApiFactory>(new TestTrelloApiFactory(Trello));
            services.AddSingleton<DevCraft.Core.Automation.IAssistLauncher>(Assist);
            services.AddSingleton<DevCraft.Core.Automation.IAgentLauncher>(Launcher);
            services.AddSingleton<DevCraft.Core.Automation.ISessionControl>(Launcher);
            services.AddSingleton<DevCraft.Core.Speech.ISpeechBackend>(Speech);
            services.AddSingleton<DevCraft.Core.Speech.ISpeechProcess>(new Announce.NoSpeechProcess());
            // The test server binds no port, and a DevCraft service may be running on the default one (WI-160 TASK-013).
            services.AddSingleton<IApiPortCheck>(new FreePortCheck());
            services.AddSingleton<DevCraft.Core.Launching.IDetachedLauncher>(Launches);
            services.AddSingleton<DevCraft.Core.Launching.IEditorDiscoverer>(Editors);
            services.AddSingleton<DevCraft.Core.Launching.ITerminalDiscovery>(Terminals);
            // WI-132 TEST-084: lets a test see the SQL the service runs (inert unless a test sets the list).
            services.ConfigureDbContext<DevCraftDbContext>(options => options.AddInterceptors(new Retrieval.CommandCapture()));
            ConfigureTestServices(services);
        });
    }

    /// <summary>Lets a derived factory replace one more service, for example the git inspector.</summary>
    protected virtual void ConfigureTestServices(IServiceCollection services)
    {
    }

    public string DataFolder => Path.Combine(Root, "data");

    public string Token => File.ReadAllText(Path.Combine(DataFolder, "api-token")).Trim();

    public HttpClient Authorized()
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token);
        return client;
    }

    public T WithDb<T>(Func<DevCraftDbContext, T> action)
    {
        using var scope = Services.CreateScope();
        var factory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<DevCraftDbContext>>();
        using var db = factory.CreateDbContext();
        return action(db);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (!_ownsRoot)
        {
            return;
        }

        try
        {
            Directory.Delete(Root, recursive: true);
        }
        catch (IOException)
        {
        }
    }
}
