namespace DevCraft.Cli;

public static class DevCraftCli
{
    public static void Run(string[] args)
    {
        // `devcraft mcp`: the DevCraft MCP server for desktop AI apps. Nothing else may write to stdout in this mode.
        if (args.Length > 0 && args[0].Equals("mcp", StringComparison.OrdinalIgnoreCase))
        {
            Environment.ExitCode = DevCraft.Core.Mcp.DevCraftMcpServer.RunStdioAsync(args.Skip(1).ToList()).GetAwaiter().GetResult();
            return;
        }

        if (args.Length > 0 && args[0].Equals("service", StringComparison.OrdinalIgnoreCase))
        {
            Environment.ExitCode = V2Commands.Service(args.Skip(1).ToList(), Console.Out);
            return;
        }

        CliHeaderContextCache.Initialize(Environment.CurrentDirectory);

        StartupContext context = StartupContextResolver.Resolve();

        if (args.Length > 0 && args[0].Equals("list", StringComparison.OrdinalIgnoreCase))
        {
            ListCommand.Run(context, args.Length > 1 ? args[1] : null);
            return;
        }

        if (args.Length > 0 && args[0].Equals("feature", StringComparison.OrdinalIgnoreCase))
        {
            FeatureCommand.Run(
                context,
                args.Skip(1).ToList(),
                new SpectreConsoleInteraction(),
                new FeatureAiSessionLauncher());
            return;
        }

        if (args.Length > 0 && args[0].Equals("migrate", StringComparison.OrdinalIgnoreCase))
        {
            Environment.ExitCode = V2Commands.Migrate(context.ProfileDirectory, Console.Out);
            return;
        }

        if (args.Length > 0 && args[0].Equals("merge", StringComparison.OrdinalIgnoreCase))
        {
            CatalogMergeCommand.Run(context, args.Skip(1).ToList());
            return;
        }

        IConsoleInteraction console = new SpectreConsoleInteraction();
        FeatureAiSessionLauncher sessionLauncher = new();
        bool forceInstall = args.Length > 0 && args[0].Equals("-force", StringComparison.OrdinalIgnoreCase);

        if (forceInstall && args.Length > 1)
        {
            console.WriteStatus("Unsupported argument combination. Use `devcraft -force` by itself.");
            return;
        }

        if (args.Length > 0 && args[0].Equals("select-agent", StringComparison.OrdinalIgnoreCase))
        {
            AgentSelectionCommand.Run(context, console, CommandLocator.Exists);
        }

        if (ServiceHint.ForCurrentUser() is { } hint)
        {
            console.WriteStatus(hint);
        }

        StartupFlow startupFlow = new(
            console,
            new TerminalAiProjectScanner(),
            () => TerminalAgentCatalog.Create(CommandLocator.Exists));

        if (!startupFlow.Run(context, forceInstall))
        {
            return;
        }

        DevCraftMenuCommand.Run(context, console, sessionLauncher, sessionLauncher);
    }
}
