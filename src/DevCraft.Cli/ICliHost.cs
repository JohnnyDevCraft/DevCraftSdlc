namespace DevCraft.Cli;

/// <summary>What each top-level command does; <see cref="DevCraftCli"/> only routes (Beta 12 TEST-012).</summary>
public interface ICliHost
{
    int RunMcp(IReadOnlyList<string> args);

    int RunService(IReadOnlyList<string> args);

    int RunMigrate();

    int RunList(string? category);

    int RunFeature(IReadOnlyList<string> args);

    int RunMerge(IReadOnlyList<string> args);

    int RunSelectAgent();

    /// <summary><c>-force</c>: repairs the repository <c>.devcraft</c> folder only.</summary>
    int RunRepositoryRepair();

    /// <summary>No argument: probe the service, resolve scope, open the main menu.</summary>
    int RunMenu();

    void WriteError(string message);
}
