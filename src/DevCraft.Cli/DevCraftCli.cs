namespace DevCraft.Cli;

public static class DevCraftCli
{
    public static void Run(string[] args) => Environment.ExitCode = Run(args, new ProcessCliHost());

    /// <summary>
    /// Routes the command line. <c>mcp</c> and <c>service</c> are decided first, before anything can write to stdout or
    /// probe the service (R1.10).
    /// </summary>
    public static int Run(IReadOnlyList<string> args, ICliHost host)
    {
        string? command = args.Count > 0 ? args[0] : null;
        bool Is(string name) => string.Equals(command, name, StringComparison.OrdinalIgnoreCase);
        IReadOnlyList<string> rest = args.Skip(1).ToList();

        if (Is("mcp"))
        {
            return host.RunMcp(rest);
        }

        if (Is("service"))
        {
            return host.RunService(rest);
        }

        if (Is("list"))
        {
            return host.RunList(rest.Count > 0 ? rest[0] : null);
        }

        if (Is("feature"))
        {
            return host.RunFeature(rest);
        }

        if (Is("migrate"))
        {
            return host.RunMigrate();
        }

        if (Is("merge"))
        {
            return host.RunMerge(rest);
        }

        if (Is("select-agent"))
        {
            return host.RunSelectAgent();
        }

        if (Is("-force"))
        {
            if (rest.Count > 0)
            {
                host.WriteError("Unsupported argument combination. Use `devcraft -force` by itself.");
                return 2;
            }

            return host.RunRepositoryRepair();
        }

        return host.RunMenu();
    }
}
