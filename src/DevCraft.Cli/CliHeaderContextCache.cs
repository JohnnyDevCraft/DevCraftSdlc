namespace DevCraft.Cli;

// The header's folder, branch, and ahead/behind count. Read at startup, and again by Refresh each time a
// command finishes (see IConsoleInteraction.ShowMenuShell), so a branch switch shows on the next menu.
internal static class CliHeaderContextCache
{
    private static string? directory;
    private static CliHeaderContext? current;

    public static CliHeaderContext Current
        => current ??= CliHeaderContextProvider.Create(Directory());

    public static void Initialize(string startDirectory)
    {
        directory = startDirectory;
        Refresh();
    }

    public static void Refresh()
        => current = CliHeaderContextProvider.Create(Directory());

    internal static void SetForTesting(CliHeaderContext headerContext)
        => current = headerContext;

    private static string Directory()
        => directory ?? Environment.CurrentDirectory;
}
