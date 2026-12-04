using DevCraft.Core.Automation;

namespace DevCraft.Core.Scope;

/// <summary>
/// One spelling per folder, so a launch directory and a tracked checkout compare equal: home expanded, full path,
/// symlinks resolved segment by segment, no trailing separator (Beta 12 TASK-008, Research F7).
/// </summary>
public static class PathCanonicalizer
{
    /// <summary>Default macOS and Windows volumes ignore case; Linux file systems do not.</summary>
    public static readonly bool IgnoreCase = !OperatingSystem.IsLinux();

    public static string Canonicalize(string path) => Canonicalize(path, depth: 0);

    private static string Canonicalize(string path, int depth)
    {
        var full = Path.GetFullPath(WorkingCopyAllocator.ExpandHome(path.Trim()));
        var root = Path.GetPathRoot(full) ?? "";
        var current = root;
        foreach (var segment in full[root.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, segment);
            current = ResolveLink(current, depth);
        }

        return Path.TrimEndingDirectorySeparator(current);
    }

    public static bool Same(string first, string second, bool? ignoreCase = null) =>
        string.Equals(Canonicalize(first), Canonicalize(second),
            ignoreCase ?? IgnoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    private static string ResolveLink(string path, int depth)
    {
        try
        {
            var info = new DirectoryInfo(path);
            if (!info.Exists || info.LinkTarget is null)
            {
                return path;
            }

            var target = info.ResolveLinkTarget(returnFinalTarget: true);
            // The target may itself sit under a link (macOS /var is /private/var), so it is canonicalized too.
            return target is null || depth > 16 ? path : Canonicalize(target.FullName, depth + 1);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return path;
        }
    }
}
