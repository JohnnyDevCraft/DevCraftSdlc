using DevCraft.Core.Automation;

namespace DevCraft.Core.Launching;

/// <summary>
/// Looks for VS Code and VS Code Insiders by install location and on the PATH (WI-143 TASK-015, Research Topic 4), and
/// keeps one entry per real install: a PATH command that links into a found bundle is that bundle. Forms other than the
/// macOS bundle are unit-tested only and marked unverified in the release notes (D10).
/// </summary>
public sealed class EditorDiscoverer(TerminalPlatform platform, EditorProbe probe) : IEditorDiscoverer
{
    public const string StableName = "Visual Studio Code";
    public const string InsidersName = "Visual Studio Code - Insiders";

    public EditorDiscoverer()
        : this(TerminalCommand.Current, EditorProbe.System())
    {
    }

    public IReadOnlyList<EditorInstall> Discover()
    {
        var found = new List<(string Product, string Path)>();
        var keys = new List<string>();
        foreach (var (product, path, fromPath) in Candidates())
        {
            (string Launch, string Key)? install;
            try
            {
                install = InstallOf(path, fromPath);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
            {
                install = null;
            }

            if (install is { } i && !keys.Any(k => SamePath(k, i.Key)))
            {
                keys.Add(i.Key);
                found.Add((product, i.Launch));
            }
        }

        return found.Select(f => new EditorInstall(Id(f.Product, f.Path), Name(f, found), f.Path, f.Product)).ToList();
    }

    private IEnumerable<(string Product, string Path, bool FromPath)> Candidates()
    {
        switch (platform)
        {
            case TerminalPlatform.MacOS:
                foreach (var product in new[] { StableName, InsidersName })
                {
                    yield return (product, $"/Applications/{product}.app", false);
                    yield return (product, $"{probe.Home.TrimEnd('/')}/Applications/{product}.app", false);
                }

                yield return (StableName, OnPath("code"), true);
                yield return (InsidersName, OnPath("code-insiders"), true);
                break;
            case TerminalPlatform.Windows:
                foreach (var root in new[] { probe.LocalAppData is null ? null : probe.LocalAppData.TrimEnd('\\') + @"\Programs", probe.ProgramFiles?.TrimEnd('\\') })
                {
                    if (root is not null)
                    {
                        yield return (StableName, root + @"\Microsoft VS Code\Code.exe", false);
                        yield return (InsidersName, root + @"\Microsoft VS Code Insiders\Code - Insiders.exe", false);
                    }
                }

                yield return (StableName, OnPath("code"), true);
                yield return (InsidersName, OnPath("code-insiders"), true);
                break;
            default:
                yield return (StableName, OnPath("code"), true);
                yield return (InsidersName, OnPath("code-insiders"), true);
                yield return (StableName, "/snap/bin/code", false);
                yield return (StableName, "/var/lib/flatpak/exports/bin/com.visualstudio.code", false);
                yield return (StableName, $"{probe.Home.TrimEnd('/')}/.local/share/flatpak/exports/bin/com.visualstudio.code", false);
                break;
        }
    }

    private string OnPath(string name) => probe.FindOnPath(name) ?? "";

    /// <summary>
    /// The path to launch and the key that identifies the install: the macOS bundle containing the candidate, Code.exe beside
    /// a bin\code.cmd, or on Linux the candidate as found, keyed by its resolved file. A Linux launcher is never replaced by
    /// its link target: /snap/bin/code links to /usr/bin/snap, which must be started under its own name (PR #16 review S4).
    /// </summary>
    private (string Launch, string Key)? InstallOf(string candidate, bool fromPath)
    {
        if (string.IsNullOrEmpty(candidate))
        {
            return null;
        }

        if (platform == TerminalPlatform.Windows)
        {
            if (candidate.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase))
            {
                // ...\Microsoft VS Code\bin\code.cmd belongs to ...\Microsoft VS Code\Code.exe; code.cmd itself is never run.
                var bin = candidate[..Math.Max(0, candidate.LastIndexOf('\\'))];
                var root = bin[..Math.Max(0, bin.LastIndexOf('\\'))];
                var exe = root + (candidate.Contains("insiders", StringComparison.OrdinalIgnoreCase) ? @"\Code - Insiders.exe" : @"\Code.exe");
                return probe.FileExists(exe) ? (exe, exe) : null;
            }

            return probe.FileExists(candidate) ? (candidate, candidate) : null;
        }

        if (!fromPath && !probe.FileExists(candidate))
        {
            return null;
        }

        if (candidate.EndsWith(".app", StringComparison.Ordinal))
        {
            return (candidate, candidate);
        }

        var resolved = probe.ResolveLink(candidate);
        if (platform == TerminalPlatform.MacOS && resolved.IndexOf(".app/", StringComparison.Ordinal) is var bundle and > 0)
        {
            var app = resolved[..(bundle + 4)];
            return (app, app);
        }

        // Every snap app links to the same /usr/bin/snap, so a snap is keyed by its own path.
        var key = resolved.EndsWith("/snap", StringComparison.Ordinal) ? candidate : resolved;
        return (candidate, key);
    }

    private bool SamePath(string a, string b) =>
        string.Equals(a.TrimEnd('/', '\\'), b.TrimEnd('/', '\\'), platform == TerminalPlatform.Windows ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    private string Id(string product, string path) =>
        (product == InsidersName ? "vscode-insiders:" : "vscode:") + (platform == TerminalPlatform.Windows ? path.ToLowerInvariant() : path);

    /// <summary>The product name, plus the install's folder (home shown as <c>~</c>) when another install has the same name (R1.2).</summary>
    private string Name((string Product, string Path) install, List<(string Product, string Path)> all)
    {
        if (all.Count(a => a.Product == install.Product) < 2)
        {
            return install.Product;
        }

        var separator = platform == TerminalPlatform.Windows ? '\\' : '/';
        var folder = install.Path[..Math.Max(1, install.Path.LastIndexOf(separator))];
        var home = probe.Home.TrimEnd('/', '\\');
        if (folder.StartsWith(home + separator, StringComparison.Ordinal) || folder == home)
        {
            folder = "~" + folder[home.Length..];
        }

        return $"{install.Product} ({folder})";
    }
}
