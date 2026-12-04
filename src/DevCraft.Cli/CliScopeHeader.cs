namespace DevCraft.Cli;

/// <summary>
/// The scope line of the header, for example <c>Scope: Global</c>. Set by the menu once the launch scope is resolved;
/// the header never works it out from git itself (Beta 12 TASK-011).
/// </summary>
public static class CliScopeHeader
{
    // Per thread: the CLI runs its menus on one thread, and parallel tests must not see each other's scope.
    [ThreadStatic]
    private static string? label;

    public static string? Label
    {
        get => label;
        set => label = value;
    }
}
