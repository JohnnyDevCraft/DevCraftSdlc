using DevCraft.Core.Automation;

namespace DevCraft.Core.ServiceControl;

/// <summary>
/// The full path with the links of every folder in it resolved, so one file reached by two names compares equal (on macOS
/// <c>/tmp</c> is a link, and the system reports a process under <c>/private/tmp</c>). Parts that do not exist are kept.
/// </summary>
public static class LinkedPath
{
    /// <summary>More links than this in one path is a loop.</summary>
    private const int MostLinks = 40;

    public static string Resolve(string path)
    {
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        var links = 0;
        var resolved = Walk(full, ref links);
        return OperatingSystem.IsWindows() ? LongName(resolved) : resolved;
    }

    /// <summary>Whether both paths name one file, without letter case on macOS and Windows.</summary>
    public static bool Same(string left, string right) =>
        string.Equals(Resolve(left), Resolve(right), OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase);

    private static string Walk(string full, ref int links)
    {
        var root = Path.GetPathRoot(full)!;
        var current = root;
        foreach (var part in full[root.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            var next = Path.Combine(current, part);
            if (LinkTarget(next) is { } target && ++links <= MostLinks)
            {
                next = Walk(Path.TrimEndingDirectorySeparator(Path.GetFullPath(target, current)), ref links);
            }

            current = next;
        }

        return current;
    }

    private static string? LinkTarget(string path)
    {
        try
        {
            return new FileInfo(path).LinkTarget;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Only what exists has a long name, so the deepest existing folder is expanded and the rest is kept.</summary>
    private static string LongName(string path)
    {
        if (!OperatingSystem.IsWindows())
        {
            return path;
        }

        if (File.Exists(path) || Directory.Exists(path) || Path.GetDirectoryName(path) is not { } parent)
        {
            return WindowsNative.LongPath(path);
        }

        return Path.Combine(LongName(parent), Path.GetFileName(path));
    }
}
