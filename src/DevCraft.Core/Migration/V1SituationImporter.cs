using System.Globalization;
using System.Text.Json;
using DevCraft.Core.Data;

namespace DevCraft.Core.Migration;

/// <summary>
/// Imports Version 1 situational awareness from file storage: people, log entries and summaries (DB-17). The rows go
/// through <see cref="V1SituationRowMapper"/>, so ids are stable, a second run adds nothing, and compressed history is
/// marked as summarized in Version 1 (R7.11, R7.12). The files are only read. A MongoDB store is left to
/// <c>devcraft migrate</c>.
/// </summary>
public sealed class V1SituationImporter(DevCraftDbContext db)
{
    /// <summary>Imports the profile's flat files; orphan counts are measured against <paramref name="scale"/> (TASK-073).</summary>
    public V1SituationReport Import(string profileFolder, string? scale = null)
    {
        var report = new V1SituationReport { ProfileFolder = profileFolder, Scale = Configuration.SituationSettings.NormalizeScale(scale) };
        if (StorageIsDatabase(profileFolder))
        {
            report.Errors.Add("Version 1 keeps situational awareness in MongoDB. Run `devcraft migrate` in a terminal to import it.");
            return report;
        }

        var folder = Path.Combine(profileFolder, "situation");
        if (!Directory.Exists(folder))
        {
            report.Errors.Add($"No Version 1 situational awareness folder in {profileFolder}.");
            return report;
        }

        var people = Rows(Path.Combine(folder, "people.json"), report).Select(row => new V1PersonRow(
            Text(row, "RowId"),
            Text(row, "FirstName") ?? "",
            Text(row, "LastName") ?? "",
            Text(row, "Email"),
            Text(row, "Phone"),
            Text(row, "Relation"),
            Text(row, "Status"),
            Text(row, "JobTitle"),
            Text(row, "AssignedTeam"),
            Text(row, "Organization"),
            Date(row, "InactiveDate"))).ToList();
        var entries = Rows(Path.Combine(folder, "log-entries.json"), report).Select(row => new V1SituationRow(
            Text(row, "RowId"), Date(row, "DateTime"), Text(row, "LogData") ?? "", Text(row, "ContextType"), Flag(row, "IsCompressed"))).ToList();
        var summaries = Rows(Path.Combine(folder, "summaries.json"), report).Select(row => new V1SituationRow(
            Text(row, "RowId"), Date(row, "DateTime"), Text(row, "SummaryData") ?? "", Text(row, "Type"), Flag(row, "IsCompressed"))).ToList();
        return new V1SituationRowMapper(db, scale).Apply(new V1SituationRows(people, entries, summaries), report);
    }

    private static bool StorageIsDatabase(string profileFolder)
    {
        var path = Path.Combine(profileFolder, "configure.json");
        if (!File.Exists(path))
        {
            return false;
        }

        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(path));
            return document.RootElement.ValueKind == JsonValueKind.Object
                   && string.Equals(Text(document.RootElement, "SituationStorage"), "database", StringComparison.OrdinalIgnoreCase);
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static List<JsonElement> Rows(string path, V1SituationReport report)
    {
        if (!File.Exists(path))
        {
            return [];
        }

        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(path));
            var root = document.RootElement;
            var array = root.ValueKind == JsonValueKind.Array
                ? root
                : root.ValueKind == JsonValueKind.Object ? root.EnumerateObject().Select(p => p.Value).FirstOrDefault(v => v.ValueKind == JsonValueKind.Array) : default;
            return array.ValueKind == JsonValueKind.Array ? array.EnumerateArray().Select(e => e.Clone()).ToList() : [];
        }
        catch (JsonException exception)
        {
            report.Errors.Add($"{Path.GetFileName(path)} could not be read: {exception.Message}");
            return [];
        }
    }

    private static string? Text(JsonElement row, string name)
    {
        foreach (var property in row.EnumerateObject())
        {
            if (property.Name.Equals(name, StringComparison.OrdinalIgnoreCase) && property.Value.ValueKind == JsonValueKind.String)
            {
                return property.Value.GetString();
            }
        }

        return null;
    }

    private static bool Flag(JsonElement row, string name)
    {
        foreach (var property in row.EnumerateObject())
        {
            if (property.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                return property.Value.ValueKind == JsonValueKind.True
                       || (property.Value.ValueKind == JsonValueKind.String && bool.TryParse(property.Value.GetString(), out var flag) && flag);
            }
        }

        return false;
    }

    private static DateTime? Date(JsonElement row, string name) =>
        DateTimeOffset.TryParse(Text(row, name), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var value) ? value.UtcDateTime : null;
}
