using DevCraft.Cli.Menus;
using DevCraft.Cli.Scope;
using DevCraft.Core.Api;
using DevCraft.Service.Tests;

namespace DevCraft.Cli.Tests.Beta12;

/// <summary>
/// The real CLI client against the real service in memory (<see cref="ServiceFactory"/>), plus a temp profile and launch
/// folder, so a test can check what a menu session leaves on disk. Agent launches are recorded by the factory.
/// </summary>
public sealed class CliIntegrationHarness : IDisposable
{
    public CliIntegrationHarness(ServiceFactory factory, string? tokenFile = null)
    {
        Factory = factory;
        factory.CreateClient().Dispose();
        Recorder = new RecordingDelegatingHandler(factory.Server.CreateHandler());
        Connection = new DevCraftApiConnection("http://localhost", tokenFile ?? Path.Combine(factory.DataFolder, "api-token"), Recorder);
        Client = new DevCraftApiClient(Connection);
        Folder = Path.Combine(Path.GetTempPath(), "devcraft-cli-it-" + Guid.NewGuid().ToString("N"));
        LaunchDirectory = Directory.CreateDirectory(Path.Combine(Folder, "launch")).FullName;
        ProfileDirectory = Directory.CreateDirectory(Path.Combine(Folder, "profile", ".DevCraft")).FullName;
    }

    public ServiceFactory Factory { get; }

    public RecordingDelegatingHandler Recorder { get; }

    public DevCraftApiConnection Connection { get; }

    public DevCraftApiClient Client { get; }

    public string Folder { get; }

    public string LaunchDirectory { get; }

    public string ProfileDirectory { get; }

    public CliSession Session(FakeConsoleInteraction console, LaunchScope? scope = null) =>
        new(Client, console, scope ?? LaunchScope.Global, LaunchDirectory, new ServiceUnavailableMenu(console, () => null, "AppConfig.json", 5517));

    /// <summary>Every file under the launch and profile folders, to compare before and after a session.</summary>
    public IReadOnlyList<string> Files() =>
        Directory.GetFiles(Folder, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(Folder, f)).Order().ToList();

    public void Dispose()
    {
        Connection.Dispose();
        try
        {
            Directory.Delete(Folder, recursive: true);
        }
        catch (IOException)
        {
        }
    }
}
