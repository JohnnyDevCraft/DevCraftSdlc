using System.Security.Cryptography;
using System.Text;
using DevCraft.Core.Configuration;
using DevCraft.Core.Data;
using V2 = DevCraft.Core.Domain;

namespace DevCraft.Cli;

public sealed class V1MigrationReport
{
    public string BackupFolder { get; set; } = "";
    public int ProjectsMigrated { get; set; }
    public int ReposMigrated { get; set; }
    public int FeaturesMigrated { get; set; }
    public int DocumentsMigrated { get; set; }
    public int LibraryItemsMigrated { get; set; }
    public int PeopleMigrated { get; set; }
    public int LogEntriesMigrated { get; set; }
    public int SummariesMigrated { get; set; }
    public List<string> Unmapped { get; } = [];
}

/// <summary>
/// Copies Version 1 data into the Version 2 database (DB-3, DB-5 to DB-10, CL-025). It backs up the Version 1 files
/// first, never changes them, and skips records that already exist, so it can run again safely.
/// </summary>
public sealed class V1Migrator(string profileDirectory, string appConfigPath, DevCraftDbContext db)
{
    private readonly V1MigrationReport _report = new();

    public V1MigrationReport Migrate()
    {
        _report.BackupFolder = Backup();
        var configuration = File.Exists(Path.Combine(profileDirectory, "configure.json"))
            ? ProfileConfigurationReader.Read(profileDirectory)
            : null;
        if (configuration is not null)
        {
            MigrateLibrary(configuration);
            MigrateSettings(configuration);
        }

        MigrateSoul();
        MigrateProjectsAndFeatures();
        if (configuration is not null)
        {
            MigrateSituation(configuration);
        }

        db.SaveChanges();
        return _report;
    }

    private string Backup()
    {
        var target = Path.Combine(profileDirectory, "backups", $"v2-migration-{DateTime.UtcNow:yyyyMMddTHHmmssfffZ}");
        Directory.CreateDirectory(target);
        foreach (var file in new[] { "configure.json", "soul.md" })
        {
            var source = Path.Combine(profileDirectory, file);
            if (File.Exists(source))
            {
                File.Copy(source, Path.Combine(target, file), overwrite: true);
            }
        }

        foreach (var folder in new[] { "features", "situation" })
        {
            CopyFolder(Path.Combine(profileDirectory, folder), Path.Combine(target, folder));
        }

        return target;
    }

    private static void CopyFolder(string source, string target)
    {
        if (!Directory.Exists(source))
        {
            return;
        }

        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var destination = Path.Combine(target, Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(file, destination, overwrite: true);
        }
    }

    private void MigrateLibrary(DevCraftProfileConfiguration configuration)
    {
        var result = new DevCraft.Core.Library.V1LibraryImporter(db).Import(profileDirectory);
        _report.LibraryItemsMigrated += result.Added;
        _report.Unmapped.AddRange(result.Errors.Select(e => "Library item " + e));
        if (configuration.Templates.Count > 0)
        {
            _report.Unmapped.Add($"{configuration.Templates.Count} artifact templates were not migrated: Version 2 keeps feature documents in the database.");
        }
    }

    private void MigrateSettings(DevCraftProfileConfiguration configuration)
    {
        AppConfigStore.Merge(appConfigPath);
        var config = AppConfigStore.Load(appConfigPath);
        if (string.IsNullOrWhiteSpace(config.Git.BranchTemplate) && !string.IsNullOrWhiteSpace(configuration.GitTooling.BranchTemplate))
        {
            config.Git.BranchTemplate = configuration.GitTooling.BranchTemplate;
            config.Git.BranchVariables = new Dictionary<string, string>(configuration.GitTooling.BranchVariables);
        }

        config.FeatureTypes = [.. configuration.FeatureTypes];
        config.Situation.Enabled = configuration.SituationEnabled;
        config.Situation.Scale = configuration.SituationScale;
        AppConfigStore.Save(appConfigPath, config);
    }

    /// <summary><c>soul.md</c> moves beside <c>AppConfig.json</c> (RT-10); usually it is already there.</summary>
    private void MigrateSoul()
    {
        var source = Path.Combine(profileDirectory, "soul.md");
        var target = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(appConfigPath))!, "soul.md");
        if (File.Exists(source) && !File.Exists(target))
        {
            File.Copy(source, target);
        }
    }

    /// <summary>Projects, repositories, features and their Work Items, through the importer the desktop app uses (DB-14).</summary>
    private void MigrateProjectsAndFeatures()
    {
        if (!File.Exists(SystemCentralProjectsStore.PathFor(profileDirectory)))
        {
            return;
        }

        var result = new DevCraft.Core.Migration.V1ProjectImporter(db).Import(profileDirectory);
        _report.ProjectsMigrated += result.ProjectsAdded;
        _report.ReposMigrated += result.ReposAdded;
        _report.FeaturesMigrated += result.FeaturesAdded;
        _report.DocumentsMigrated += result.DocumentsAdded + result.AttachmentsAdded;
        _report.Unmapped.AddRange(result.Notes);
        _report.Unmapped.AddRange(result.Errors);
        if (result.BinaryFilesSkipped > 0)
        {
            _report.Unmapped.Add($"{result.BinaryFilesSkipped} binary files in feature folders were not copied.");
        }
    }

    public static V2.WorkItemSystem SystemOf(string? url)
    {
        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            return V2.WorkItemSystem.AdHoc;
        }

        var host = uri.Host.ToLowerInvariant();
        if (host.EndsWith("trello.com", StringComparison.Ordinal))
        {
            return V2.WorkItemSystem.Trello;
        }

        if (host.EndsWith("atlassian.net", StringComparison.Ordinal))
        {
            return V2.WorkItemSystem.Jira;
        }

        return host.EndsWith("dev.azure.com", StringComparison.Ordinal) || host.EndsWith("visualstudio.com", StringComparison.Ordinal)
            ? V2.WorkItemSystem.ADO
            : V2.WorkItemSystem.CustomUrl;
    }

    private void MigrateSituation(DevCraftProfileConfiguration configuration)
    {
        if (configuration.SituationStorage != SituationStorage.Database)
        {
            var result = new DevCraft.Core.Migration.V1SituationImporter(db).Import(profileDirectory);
            _report.PeopleMigrated += result.PeopleAdded;
            _report.LogEntriesMigrated += result.LogEntriesAdded;
            _report.SummariesMigrated += result.SummariesAdded;
            _report.Unmapped.AddRange(result.Errors.Where(e => !e.StartsWith("No Version 1 situational", StringComparison.Ordinal)));
            return;
        }

        SituationSnapshot snapshot;
        try
        {
            snapshot = SituationStoreFactory.Create(profileDirectory, configuration).Read(uncompressedOnly: false);
        }
        catch (Exception exception)
        {
            _report.Unmapped.Add("Situational awareness was not migrated: " + exception.Message);
            return;
        }

        foreach (var person in snapshot.People)
        {
            var id = StableId(person.RowId);
            if (db.People.Any(p => p.Id == id))
            {
                continue;
            }

            db.People.Add(new V2.Person
            {
                Id = id,
                FirstName = person.FirstName,
                LastName = person.LastName,
                EmailAddress = person.Email,
                CellPhone = person.Phone,
                Company = person.Organization,
                Division = person.AssignedTeam,
                Role = person.JobTitle,
                Relationship = person.Relation,
                Active = !person.Status.Equals("INACTIVE", StringComparison.OrdinalIgnoreCase),
                InactiveDate = person.InactiveDate?.UtcDateTime,
            });
            _report.PeopleMigrated++;
        }

        foreach (var entry in snapshot.LogEntries)
        {
            var id = StableId(entry.RowId);
            if (db.SALogEntries.Any(e => e.Id == id))
            {
                continue;
            }

            db.SALogEntries.Add(new V2.SALogEntry { Id = id, LogDate = entry.DateTime.UtcDateTime, Contents = entry.LogData, ContextType = V2.LogContext.General });
            _report.LogEntriesMigrated++;
        }

        foreach (var summary in snapshot.Summaries)
        {
            var id = StableId(summary.RowId);
            if (db.LogSummaries.Any(s => s.Id == id))
            {
                continue;
            }

            V2.SummaryType? type = summary.Type.ToLowerInvariant() switch
            {
                "day" or "daily" => V2.SummaryType.Daily,
                "week" => V2.SummaryType.Weekly,
                "sprint" => V2.SummaryType.Sprint,
                "month" => V2.SummaryType.Month,
                "quarter" => V2.SummaryType.Quarterly,
                "year" => V2.SummaryType.Annually,
                _ => null,
            };
            if (type is null)
            {
                _report.Unmapped.Add($"Summary {summary.RowId}: type '{summary.Type}' has no Version 2 match.");
                continue;
            }

            db.LogSummaries.Add(new V2.LogSummary { Id = id, DateCreated = summary.DateTime.UtcDateTime, Contents = summary.SummaryData, SummaryType = type.Value });
            _report.SummariesMigrated++;
        }
    }

    /// <summary>The Version 1 ID when it is a GUID, otherwise a GUID derived from it, so reruns find the same row.</summary>
    private static Guid StableId(string value) =>
        Guid.TryParse(value, out var id) ? id : new Guid(MD5.HashData(Encoding.UTF8.GetBytes(value)));
}
