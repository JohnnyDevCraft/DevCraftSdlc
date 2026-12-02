using System.Text.Json;
using DevCraft.Core.Data;

namespace DevCraft.Core.Library;

public sealed record LibraryKindResult(string Kind, int Added, int Skipped, int Updated = 0, int Unchanged = 0, int LocallyModified = 0, int Failed = 0);

public sealed class LibraryImportResult
{
    public string ProfileFolder { get; init; } = "";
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
    public static string DefaultProfileFolder() =>
        Environment.GetEnvironmentVariable("DEVCRAFT_PROFILE_HOME") is { Length: > 0 } configured
            ? Path.Combine(configured, ".DevCraft")
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".DevCraft");

    public LibraryImportResult Import(string profileFolder)
    {
        var result = new LibraryImportResult { ProfileFolder = profileFolder };
        if (!File.Exists(Path.Combine(profileFolder, "configure.json")))
        {
            result.Errors.Add($"No DevCraft 1.x catalog (configure.json) in {profileFolder}.");
            return result;
        }

        LibraryImportReport report;
        try
        {
            report = new LibraryCatalogImporter(db).Import(profileFolder, BundledLibraryImport.Source);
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

        foreach (var item in report.Items.Where(i => i.Outcome == LibraryImportOutcome.Failed))
        {
            result.Errors.Add($"{item.Name}: {item.Reason}");
        }

        return result;
    }
}
