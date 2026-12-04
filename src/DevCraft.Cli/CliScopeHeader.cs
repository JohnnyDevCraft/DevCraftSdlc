namespace DevCraft.Cli;

/// <summary>
/// The scope line of the header, for example <c>Scope: Global</c>. Set by the menu once the launch scope is resolved;
/// the header never works it out from git itself (Beta 12 TASK-011).
/// </summary>
public static class CliScopeHeader
{
    // Flows with the execution context: prompts shown after an await (possibly on another thread) still see it, and
    // parallel tests, each in its own context, do not see each other's scope.
    private static readonly AsyncLocal<string?> label = new();

    public static string? Label
    {
        get => label.Value;
        set => label.Value = value;
    }
}
