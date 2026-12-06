namespace DevCraft.Cli.Tests.Beta13;

/// <summary>Reads tracked files from the repository the tests run in.</summary>
internal static class RepoFiles
{
    public static string Root()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "DevCraft.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }

    public static string Read(string relative) => File.ReadAllText(Path.Combine(Root(), relative));
}
