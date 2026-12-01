using System.Globalization;
using System.Text.Json;
using DevCraft.Core.Data;
using DevCraft.Core.Domain;

namespace DevCraft.Core.Migration;

public sealed class V1SituationReport
{
    public string ProfileFolder { get; init; } = "";
    public int PeopleAdded { get; set; }
    public int LogEntriesAdded { get; set; }
    public int SummariesAdded { get; set; }
    public int Skipped { get; set; }
    public List<string> Errors { get; } = [];
}

/// <summary>
/// Imports Version 1 situational awareness from file storage: people, log entries and summaries (DB-17). Records keep
/// their Version 1 IDs, so a second run skips them. A MongoDB store is left to <c>devcraft migrate</c>.
/// </summary>
public sealed class V1SituationImporter(DevCraftDbContext db)
{
    public V1SituationReport Import(string profileFolder)
    {
        var report = new V1SituationReport { ProfileFolder = profileFolder };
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

        foreach (var row in Rows(Path.Combine(folder, "people.json"), report))
        {
            var id = V1ProjectImporter.StableId(Text(row, "RowId") ?? Guid.NewGuid().ToString());
            if (db.People.Any(p => p.Id == id) || db.People.Local.Any(p => p.Id == id))
            {
                report.Skipped++;
                continue;
            }

            db.People.Add(new Person
            {
                Id = id,
                FirstName = Text(row, "FirstName") ?? "",
                LastName = Text(row, "LastName") ?? "",
                EmailAddress = Text(row, "Email"),
                CellPhone = Text(row, "Phone"),
                Company = Text(row, "Organization"),
                Division = Text(row, "AssignedTeam"),
                Role = Text(row, "JobTitle"),
                Relationship = Text(row, "Relation"),
                Active = !string.Equals(Text(row, "Status"), "INACTIVE", StringComparison.OrdinalIgnoreCase),
                InactiveDate = Date(row, "InactiveDate"),
            });
            report.PeopleAdded++;
        }

        foreach (var row in Rows(Path.Combine(folder, "log-entries.json"), report))
        {
            var id = V1ProjectImporter.StableId(Text(row, "RowId") ?? Guid.NewGuid().ToString());
            if (db.SALogEntries.Any(e => e.Id == id) || db.SALogEntries.Local.Any(e => e.Id == id))
            {
                report.Skipped++;
                continue;
            }

            db.SALogEntries.Add(new SALogEntry { Id = id, LogDate = Date(row, "DateTime") ?? DateTime.UtcNow, Contents = Text(row, "LogData") ?? "", ContextType = LogContext.General });
            report.LogEntriesAdded++;
        }

        foreach (var row in Rows(Path.Combine(folder, "summaries.json"), report))
        {
            var rowId = Text(row, "RowId") ?? Guid.NewGuid().ToString();
            var id = V1ProjectImporter.StableId(rowId);
            if (db.LogSummaries.Any(s => s.Id == id) || db.LogSummaries.Local.Any(s => s.Id == id))
            {
                report.Skipped++;
                continue;
            }

            var typeName = Text(row, "Type") ?? "";
            SummaryType? type = typeName.ToLowerInvariant() switch
            {
                "day" or "daily" => SummaryType.Daily,
                "week" or "weekly" => SummaryType.Weekly,
                "sprint" => SummaryType.Sprint,
                "month" or "monthly" => SummaryType.Month,
                "quarter" or "quarterly" => SummaryType.Quarterly,
                "year" or "annual" or "annually" => SummaryType.Annually,
                _ => null,
            };
            if (type is null)
            {
                report.Errors.Add($"Summary {rowId}: type '{typeName}' has no Version 2 match; skipped.");
                continue;
            }

            db.LogSummaries.Add(new LogSummary { Id = id, DateCreated = Date(row, "DateTime") ?? DateTime.UtcNow, Contents = Text(row, "SummaryData") ?? "", SummaryType = type.Value });
            report.SummariesAdded++;
        }

        db.SaveChanges();
        return report;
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

    private static DateTime? Date(JsonElement row, string name) =>
        DateTimeOffset.TryParse(Text(row, name), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var value) ? value.UtcDateTime : null;
}
