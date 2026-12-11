using DevCraft.Core.Configuration;

namespace DevCraft.Core.Launching;

/// <summary>
/// The operator's VS Code selection against what is installed (WI-143 R1.4, R1.6, A4): empty means the first detected
/// install; a saved install that is gone is reported stale and refused, never silently swapped for another.
/// </summary>
public static class EditorChoice
{
    public const string NoneFound =
        "No Visual Studio Code installation was found. Install it from https://code.visualstudio.com (on macOS, in Applications), or put its `code` command on the PATH of the DevCraft service, then Rescan.";

    public static string Stale(string path) =>
        $"The saved Visual Studio Code installation ({path}) was not found. Choose another installation in Settings, or reinstall it and Rescan.";

    public static EditorListing List(IReadOnlyList<EditorInstall> found, VsCodeSelection saved)
    {
        var items = found.Select(i => new EditorItem(i.Id, i.Name, i.Path, true, true, null)).ToList();
        var id = saved.Id?.Trim() ?? "";
        if (id.Length > 0 && !found.Any(i => i.Id == id))
        {
            var path = string.IsNullOrWhiteSpace(saved.Path) ? id : saved.Path;
            // The product comes from the saved id, so a stale Insiders install is not labelled as stable (PR #16 review nit).
            var product = id.StartsWith("vscode-insiders:", StringComparison.Ordinal) ? EditorDiscoverer.InsidersName : EditorDiscoverer.StableName;
            items.Add(new EditorItem(id, $"{product} (not found)", path, false, true, Stale(path)));
        }

        return new EditorListing(id, items, found.Count == 0 ? NoneFound : null);
    }

    /// <summary>The install to open, or why there is none.</summary>
    public static (EditorInstall? Install, string? Error) Resolve(IReadOnlyList<EditorInstall> found, VsCodeSelection saved)
    {
        var id = saved.Id?.Trim() ?? "";
        if (id.Length == 0)
        {
            return found.Count == 0 ? (null, NoneFound) : (found[0], null);
        }

        var install = found.FirstOrDefault(i => i.Id == id);
        return install is null ? (null, Stale(string.IsNullOrWhiteSpace(saved.Path) ? id : saved.Path)) : (install, null);
    }

    /// <summary>Null when the id may be saved: empty, unchanged, or detected now. Otherwise the reason, listing what was detected.</summary>
    public static string? Validate(string? previous, string? next, IReadOnlyList<EditorInstall> found)
    {
        var chosen = next?.Trim() ?? "";
        if (chosen.Length == 0 || chosen == (previous?.Trim() ?? "") || found.Any(i => i.Id == chosen))
        {
            return null;
        }

        var list = found.Count == 0 ? "none" : string.Join(", ", found.Select(i => $"{i.Name} [{i.Id}]"));
        return $"Visual Studio Code installation '{chosen}' is not detected on this computer, so it was not saved. Detected installations: {list}. Leave it empty to use the first one found.";
    }
}
