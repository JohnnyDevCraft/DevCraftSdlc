using System.Text.Json;
using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Core.Library;

public sealed record LibraryKindResult(string Kind, int Added, int Skipped);

public sealed class LibraryImportResult
{
    public string ProfileFolder { get; init; } = "";
    public int Added => Kinds.Sum(k => k.Added);
    public int Skipped => Kinds.Sum(k => k.Skipped);
    public List<LibraryKindResult> Kinds { get; } = [];
    public List<string> Errors { get; } = [];
}

/// <summary>
/// Imports the DevCraft 1.x library (skills, standards, architectures, project types) from a profile folder's
/// <c>configure.json</c> into the database (UI-18). Items that already exist by name are kept as they are, so operator
/// edits in Version 2 are never overwritten and the import can run again.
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
        var catalogPath = Path.Combine(profileFolder, "configure.json");
        if (!File.Exists(catalogPath))
        {
            result.Errors.Add($"No DevCraft 1.x catalog (configure.json) in {profileFolder}.");
            return result;
        }

        JsonElement catalog;
        try
        {
            catalog = JsonDocument.Parse(File.ReadAllText(catalogPath)).RootElement;
        }
        catch (JsonException exception)
        {
            result.Errors.Add($"configure.json could not be read: {exception.Message}");
            return result;
        }

        Import(catalog, "Skills", "skills", db.Skills, profileFolder, result);
        Import(catalog, "Standards", "standards", db.Standards, profileFolder, result);
        Import(catalog, "Architectures", "architectures", db.Architectures, profileFolder, result);
        Import(catalog, "ProjectTypes", "templates", db.ProjectTemplates, profileFolder, result);
        db.SaveChanges();
        return result;
    }

    private static void Import<T>(JsonElement catalog, string key, string kind, DbSet<T> set, string profileFolder, LibraryImportResult result)
        where T : LibraryItem, new()
    {
        int added = 0, skipped = 0;
        foreach (var entry in Entries(catalog, key))
        {
            var name = Text(entry, "Name");
            var relative = Text(entry, "Path");
            if (string.IsNullOrWhiteSpace(name))
            {
                continue;
            }

            if (set.Any(item => item.Name == name) || set.Local.Any(item => item.Name == name))
            {
                skipped++;
                continue;
            }

            var path = string.IsNullOrWhiteSpace(relative) ? "" : Path.Combine(profileFolder, relative);
            if (!File.Exists(path))
            {
                result.Errors.Add($"{name}: file {relative} not found.");
                continue;
            }

            set.Add(new T { Name = name, Content = File.ReadAllText(path) });
            added++;
        }

        result.Kinds.Add(new LibraryKindResult(kind, added, skipped));
    }

    private static IEnumerable<JsonElement> Entries(JsonElement catalog, string key)
    {
        foreach (var property in catalog.EnumerateObject())
        {
            if (property.Name.Equals(key, StringComparison.OrdinalIgnoreCase) && property.Value.ValueKind == JsonValueKind.Array)
            {
                return property.Value.EnumerateArray().ToList();
            }
        }

        return [];
    }

    private static string? Text(JsonElement entry, string key)
    {
        foreach (var property in entry.EnumerateObject())
        {
            if (property.Name.Equals(key, StringComparison.OrdinalIgnoreCase) && property.Value.ValueKind == JsonValueKind.String)
            {
                return property.Value.GetString();
            }
        }

        return null;
    }
}
