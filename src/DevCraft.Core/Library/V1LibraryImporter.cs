using System.Text.Json;
using DevCraft.Core.Data;

namespace DevCraft.Core.Library;

public sealed record LibraryKindResult(string Kind, int Added, int Skipped, int Updated = 0, int Unchanged = 0, int LocallyModified = 0, int Failed = 0);

public sealed class LibraryImportResult
{
    public string ProfileFolder { get; init; } = "";

    /// <summary>The source the items were imported under: <c>bundled</c>, or <c>folder:</c> and a chosen folder's canonical path.</summary>
    public string Source { get; init; } = BundledLibraryImport.Source;

    /// <summary>What happened to each item, as the repository import reports it (R6.6).</summary>
    public List<LibraryImportItem> Items { get; } = [];
    public int Added => Kinds.Sum(k => k.Added);

    /// <summary>Unchanged plus locally modified items: everything that was not added, updated or failed.</summary>
    public int Skipped => Kinds.Sum(k => k.Skipped);

    public int Updated => Kinds.Sum(k => k.Updated);
    public int Unchanged => Kinds.Sum(k => k.Unchanged);
    public int LocallyModified => Kinds.Sum(k => k.LocallyModified);
    public int Failed => Kinds.Sum(k => k.Failed);
    public List<LibraryKindResult> Kinds { get; } = [];
    public List<string> Errors { get; } = [];
}

/// <summary>
/// Imports the DevCraft 1.x profile library (<c>configure.json</c>) into the database with source <c>bundled</c>
/// (UI-18, TASK-023), using the shared <see cref="LibraryCatalogImporter"/> rules: items edited in DevCraft are never
/// overwritten and the import can run again.
/// </summary>
public sealed class V1LibraryImporter(DevCraftDbContext db)
{
    /// <summary>The source of items imported from a chosen folder: this prefix and the folder's canonical path (R6.4).</summary>
    public const string FolderSourcePrefix = "folder:";

    public static string DefaultProfileFolder() =>
        Environment.GetEnvironmentVariable("DEVCRAFT_PROFILE_HOME") is { Length: > 0 } configured
            ? Path.Combine(configured, ".DevCraft")
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".DevCraft");

    /// <summary>
    /// The canonical path of a folder an API caller chose (R6.4): <c>~</c> expanded, absolute, existing, with a
    /// <c>configure.json</c>. Otherwise null and the reason.
    /// </summary>
    public static string? ResolveChosenFolder(string? folder, out string? error)
    {
        var value = folder?.Trim() ?? "";
        if (value.Length == 0)
        {
            error = "folder is empty. Name a .devcraft folder, or send no body to import the default profile.";
            return null;
        }

        var expanded = Automation.WorkingCopyAllocator.ExpandHome(value);
        if (!Path.IsPathRooted(expanded))
        {
            error = $"The folder must be an absolute path (or start with ~): {value}";
            return null;
        }

        if (!Directory.Exists(expanded))
        {
            error = $"The folder {Path.GetFullPath(expanded)} does not exist.";
            return null;
        }

        var canonical = OnDiskCase(Scope.PathCanonicalizer.Canonicalize(expanded));
        if (!File.Exists(Path.Combine(canonical, "configure.json")))
        {
            error = $"The folder {canonical} has no configure.json, so it is not a DevCraft library folder.";
            return null;
        }

        error = null;
        return canonical;
    }

    /// <summary>The source for a chosen folder: <c>bundled</c> for the default profile, otherwise its own name (R6.4).</summary>
    public static string SourceFor(string canonicalFolder) =>
        Scope.PathCanonicalizer.Same(canonicalFolder, DefaultProfileFolder())
            ? BundledLibraryImport.Source
            : FolderSourcePrefix + OnDiskCase(canonicalFolder);

    /// <summary>
    /// The path as the volume spells it, segment by segment, on case-insensitive volumes (macOS, Windows), so
    /// <c>~/Lib/.devcraft</c> and <c>~/lib/.devcraft</c> give one source. Unchanged on Linux or for a segment that
    /// cannot be listed.
    /// </summary>
    private static string OnDiskCase(string path)
    {
        if (!Scope.PathCanonicalizer.IgnoreCase)
        {
            return path;
        }

        var root = Path.GetPathRoot(path) ?? "";
        var current = root;
        foreach (var segment in path[root.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, EntryName(current, segment));
        }

        return Path.TrimEndingDirectorySeparator(current);
    }

    private static string EntryName(string parent, string segment)
    {
        try
        {
            var names = new DirectoryInfo(parent).EnumerateFileSystemInfos().Select(e => e.Name).ToList();
            return names.FirstOrDefault(n => n == segment)
                   ?? names.FirstOrDefault(n => string.Equals(n, segment, StringComparison.OrdinalIgnoreCase))
                   ?? segment;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return segment;
        }
    }

    public LibraryImportResult Import(string profileFolder) => Import(profileFolder, BundledLibraryImport.Source, confined: false);

    /// <summary>Imports a folder <see cref="ResolveChosenFolder"/> accepted, reading only its library subfolders (AN-28).</summary>
    public LibraryImportResult ImportChosen(string canonicalFolder) => Import(canonicalFolder, SourceFor(canonicalFolder), confined: true);

    private LibraryImportResult Import(string profileFolder, string source, bool confined)
    {
        var result = new LibraryImportResult { ProfileFolder = profileFolder, Source = source };
        if (!File.Exists(Path.Combine(profileFolder, "configure.json")))
        {
            result.Errors.Add($"No DevCraft 1.x catalog (configure.json) in {profileFolder}.");
            return result;
        }

        LibraryImportReport report;
        try
        {
            report = new LibraryCatalogImporter(db).Import(profileFolder, source, confined);
        }
        catch (JsonException exception)
        {
            result.Errors.Add($"configure.json could not be read: {exception.Message}");
            return result;
        }

        return From(report, profileFolder, result);
    }

    public static LibraryImportResult From(LibraryImportReport report, string folder, LibraryImportResult? into = null)
    {
        var result = into ?? new LibraryImportResult { ProfileFolder = folder };
        foreach (var k in report.Kinds)
        {
            result.Kinds.Add(new LibraryKindResult(k.Kind, k.Added, k.Unchanged + k.LocallyModified, k.Updated, k.Unchanged, k.LocallyModified, k.Failed));
        }

        result.Items.AddRange(report.Items);
        foreach (var item in report.Items.Where(i => i.Outcome == LibraryImportOutcome.Failed))
        {
            result.Errors.Add($"{item.Name}: {item.Reason}");
        }

        return result;
    }
}
