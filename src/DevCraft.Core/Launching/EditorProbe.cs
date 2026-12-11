namespace DevCraft.Core.Launching;

/// <summary>How VS Code installs are looked for (WI-143 TASK-015): files on disk, the PATH, links resolved to their target.</summary>
public sealed record EditorProbe(
    Func<string, bool> FileExists,
    Func<string, string?> FindOnPath,
    Func<string, string> ResolveLink,
    string Home,
    string? LocalAppData,
    string? ProgramFiles)
{
    public static EditorProbe System() => new(
        path => File.Exists(path) || Directory.Exists(path),
        SearchPath,
        Resolve,
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        NullIfEmpty(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)),
        NullIfEmpty(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)));

    private static string? NullIfEmpty(string value) => string.IsNullOrEmpty(value) ? null : value;

    private static string? SearchPath(string name)
    {
        var names = OperatingSystem.IsWindows() ? new[] { name + ".cmd", name + ".exe" } : [name];
        foreach (var folder in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            foreach (var candidate in names.Select(n => Path.Combine(folder, n)))
            {
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }
        }

        return null;
    }

    private static string Resolve(string path)
    {
        try
        {
            return new FileInfo(path).ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? path;
        }
        catch (IOException)
        {
            return path;
        }
    }
}
