using DevCraft.Cli.Board;
using DevCraft.Cli.Commands;
using DevCraft.Cli.Menus;
using DevCraft.Cli.Scope;
using DevCraft.Core.Api;
using DevCraft.Core.Configuration;
using DevCraft.Core.Mcp;
using DevCraft.Core.ServiceControl;

namespace DevCraft.Cli;

/// <summary>The real commands: console, processes, the service API and the OS service manager.</summary>
public sealed class ProcessCliHost : ICliHost
{
    public int RunMcp(IReadOnlyList<string> args) =>
        Core.Mcp.DevCraftMcpServer.RunStdioAsync(args).GetAwaiter().GetResult();

    public int RunService(IReadOnlyList<string> args) => V2Commands.Service(args, Console.Out);

    public int RunMigrate() => V2Commands.Migrate(Context().ProfileDirectory, Console.Out);

    public int RunList(string? category)
    {
        using DevCraftApiConnection connection = DevCraftApiConnection.FromAppConfig();
        return LibraryListCommand.Run(category, new DevCraftApiClient(connection), Console.Out, Console.Error);
    }

    public int RunFeature(IReadOnlyList<string> args)
    {
        using DevCraftApiConnection connection = DevCraftApiConnection.FromAppConfig();
        return FeatureCliCommand.Run(args, new DevCraftApiClient(connection), Console.Out, Console.Error);
    }

    public int RunMerge(IReadOnlyList<string> args) => Library.MergeCommand.Run(Console.Out);

    public int RunSelectAgent() => Agents.SelectAgentCommand.Run(Console.Out);

    public int RunRepositoryRepair()
    {
        StartupContext context = Context();
        IConsoleInteraction console = new SpectreConsoleInteraction();
        StartupFlow startupFlow = new(console, new TerminalAiProjectScanner(), () => TerminalAgentCatalog.Create(CommandLocator.Exists));
        startupFlow.Run(context, forceInstall: true);
        return 0;
    }

    public int RunMenu()
    {
        StartupContext context = Context();
        IConsoleInteraction console = new SpectreConsoleInteraction();
        new StartupFlow(console, new TerminalAiProjectScanner(), () => TerminalAgentCatalog.Create(CommandLocator.Exists))
            .EnsureProfileAndSoul(context, legacyStores: false);

        string appConfigPath = DataFolders.AppConfigPath();
        AppConfig config = LoadConfig(appConfigPath);
        McpServerOptions options = McpServerOptions.From([], () => AppConfigStore.Load(appConfigPath));
        using DevCraftApiConnection connection = DevCraftApiConnection.From(options);
        DevCraftApiClient client = new(connection);
        ServiceUnavailableMenu recovery = new(console, () => ServiceManagerFactory.Create(ServicePaths.Default(DataFolders.Resolve(config), config.Api.Port)), appConfigPath, config.Api.Port, options.ConfigError);
        LaunchScopeService scopes = new(new ProcessGitRunner(), client, console);
        new CliStartup(client, console, recovery).Run(
            session => new MainMenu(session).Run(),
            () => scopes.Resolve(context.CurrentDirectory),
            context.CurrentDirectory);
        return 0;
    }

    public void WriteError(string message) => Console.Error.WriteLine(message);

    private static StartupContext Context()
    {
        CliHeaderContextCache.Initialize(Environment.CurrentDirectory);
        return StartupContextResolver.Resolve();
    }

    private static AppConfig LoadConfig(string path)
    {
        try
        {
            return AppConfigStore.Load(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            return new AppConfig();
        }
    }
}
