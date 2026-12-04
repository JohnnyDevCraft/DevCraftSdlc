namespace DevCraft.Cli.Tests.Beta12;

/// <summary>Finds the repository's source files for the scan tests.</summary>
internal static class SourceTree
{
    public static string Root()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "DevCraft.slnx")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);
        return directory.FullName;
    }

    /// <summary>The C# files under <c>src/&lt;relative&gt;</c>, keyed by their path relative to that folder.</summary>
    public static IReadOnlyDictionary<string, string> CSharp(string relative)
    {
        string folder = Path.Combine(Root(), "src", relative);
        return Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .ToDictionary(f => Path.GetRelativePath(folder, f).Replace('\\', '/'), File.ReadAllText);
    }
}
