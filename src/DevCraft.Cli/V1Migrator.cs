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
    private static readonly Dictionary<string, V2.FileType> ArtifactFiles = new(StringComparer.OrdinalIgnoreCase)
    {
        ["spec.md"] = V2.FileType.Spec,
        ["research.md"] = V2.FileType.Research,
        ["tasks.md"] = V2.FileType.Tasks,
        ["analysis.md"] = V2.FileType.Analysis,
        ["issues.md"] = V2.FileType.Issues,
        ["results.md"] = V2.FileType.Results,
    };

    private static readonly Dictionary<string, string> ProjectDocuments = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ARCH.md"] = nameof(V2.Project.Architecture),
        ["DISCOVERY.md"] = nameof(V2.Project.Discovery),
        ["THEME.md"] = nameof(V2.Project.Theme),
        ["DESIGN.md"] = nameof(V2.Project.Design),
        ["MODEL.md"] = nameof(V2.Project.Model),
        ["GOV.md"] = nameof(V2.Project.Governance),
    };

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
        AddLibrary(configuration.Skills, db.Skills);
        AddLibrary(configuration.Standards, db.Standards);
        AddLibrary(configuration.Architectures, db.Architectures);
        AddLibrary(configuration.ProjectTypes, db.ProjectTemplates);
        if (configuration.Templates.Count > 0)
        {
            _report.Unmapped.Add($"{configuration.Templates.Count} artifact templates were not migrated: Version 2 keeps feature documents in the database.");
        }
    }

    private void AddLibrary<T>(IReadOnlyList<ProfileCatalogDocument> documents, Microsoft.EntityFrameworkCore.DbSet<T> set)
        where T : V2.LibraryItem, new()
    {
        foreach (var document in documents)
        {
            if (set.Any(item => item.Name == document.Name) || set.Local.Any(item => item.Name == document.Name))
            {
                continue;
            }

            var path = Path.Combine(profileDirectory, document.Path);
            if (!File.Exists(path))
            {
                _report.Unmapped.Add($"Library item '{document.Name}': file {document.Path} not found.");
                continue;
            }

            set.Add(new T { Name = document.Name, Content = File.ReadAllText(path) });
            _report.LibraryItemsMigrated++;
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

    private void MigrateProjectsAndFeatures()
    {
        if (!File.Exists(SystemCentralProjectsStore.PathFor(profileDirectory)))
        {
            return;
        }

        var index = SystemCentralProjectsStore.Read(profileDirectory);
        var nextNumber = (db.WorkItems.Select(w => (int?)w.Number).Max() ?? 0) + 1;
        foreach (var source in index.Projects)
        {
            var projectId = StableId(source.ProjectKey);
            var project = db.Projects.Find(projectId);
            if (project is null)
            {
                project = new V2.Project
                {
                    Id = projectId,
                    Name = source.Name,
                    RemoteRepoUrl = NormalizeRemote(source.RepositoryRemote),
                };
                ImportProjectDocuments(project, source.WorkingCopies);
                db.Projects.Add(project);
                _report.ProjectsMigrated++;
            }

            foreach (var copy in source.WorkingCopies)
            {
                AddRepo(project, copy.Path);
            }

            db.SaveChanges();
            foreach (var feature in source.Features)
            {
                if (MigrateFeature(project, source, feature, nextNumber))
                {
                    nextNumber++;
                }
            }
        }
    }

    private static string NormalizeRemote(string? remote)
    {
        if (string.IsNullOrWhiteSpace(remote))
        {
            return "";
        }

        remote = remote.Trim();
        return remote.Contains("://", StringComparison.Ordinal) || remote.StartsWith("git@", StringComparison.Ordinal) ? remote : "https://" + remote;
    }

    private static void ImportProjectDocuments(V2.Project project, IReadOnlyList<WorkingCopy> copies)
    {
        var folder = copies.Select(c => Path.Combine(c.Path, ".devcraft")).FirstOrDefault(Directory.Exists);
        if (folder is null)
        {
            return;
        }

        foreach (var (file, property) in ProjectDocuments)
        {
            var path = Path.Combine(folder, file);
            if (!File.Exists(path))
            {
                continue;
            }

            var text = File.ReadAllText(path);
            switch (property)
            {
                case nameof(V2.Project.Architecture): project.Architecture = text; break;
                case nameof(V2.Project.Discovery): project.Discovery = text; break;
                case nameof(V2.Project.Theme): project.Theme = text; break;
                case nameof(V2.Project.Design): project.Design = text; break;
                case nameof(V2.Project.Model): project.Model = text; break;
                case nameof(V2.Project.Governance): project.Governance = text; break;
            }
        }
    }

    /// <summary>A Version 1 working copy becomes a Repo in a Repo Group named after its parent folder.</summary>
    private void AddRepo(V2.Project project, string copyPath)
    {
        var full = Path.GetFullPath(copyPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var parent = Path.GetDirectoryName(full);
        if (string.IsNullOrEmpty(parent))
        {
            _report.Unmapped.Add($"Working copy {copyPath} has no parent folder.");
            return;
        }

        var group = db.RepoGroups.Local.FirstOrDefault(g => g.Path == parent) ?? db.RepoGroups.FirstOrDefault(g => g.Path == parent);
        if (group is null)
        {
            group = new V2.RepoGroup
            {
                Name = Path.GetFileName(parent),
                Path = parent,
                SortOrder = db.RepoGroups.Count() + db.RepoGroups.Local.Count + 1,
            };
            db.RepoGroups.Add(group);
        }

        var folder = Path.GetFileName(full);
        if (db.Repos.Local.Any(r => r.ProjectId == project.Id && r.RepoGroup == group && r.FolderName == folder)
            || db.Repos.Any(r => r.ProjectId == project.Id && r.RepoGroupId == group.Id && r.FolderName == folder))
        {
            return;
        }

        db.Repos.Add(new V2.Repo { Project = project, RepoGroup = group, FolderName = folder });
        _report.ReposMigrated++;
    }

    private bool MigrateFeature(V2.Project project, SystemCentralProject source, DevCraftFeature feature, int number)
    {
        var featureId = StableId(feature.FolderName);
        if (db.Features.Any(f => f.Id == featureId))
        {
            return false;
        }

        var status = MapStatus(feature.Status, feature.Name);
        var workItem = new V2.WorkItem
        {
            Number = number,
            Name = string.IsNullOrWhiteSpace(feature.WorkItemTitle) ? feature.Name : feature.WorkItemTitle!,
            Description = feature.ShortDescription,
            System = SystemOf(feature.ExternalReference),
            ExternalId = feature.WorkItemId,
            ExternalUrl = feature.ExternalReference,
            Status = status == V2.FeatureStatus.Complete ? V2.WorkItemStatus.Complete : V2.WorkItemStatus.InProgress,
            AutomationLevel = V2.AutomationLevel.None,
        };
        workItem.Projects.Add(new V2.WorkItemProject { ProjectId = project.Id, Writes = true });
        var migrated = new V2.Feature
        {
            Id = featureId,
            Name = feature.Name,
            Description = feature.ShortDescription,
            Status = status,
            Branch = feature.Branch,
            ProjectId = project.Id,
            WorkItem = workItem,
        };

        var folder = ArtifactFolder(source, feature);
        if (folder is not null)
        {
            foreach (var file in Directory.EnumerateFiles(folder))
            {
                var name = Path.GetFileName(file);
                if (ArtifactFiles.TryGetValue(name, out var type))
                {
                    migrated.Docs.Add(new V2.FeatureDoc { Type = type, Contents = File.ReadAllText(file) });
                    _report.DocumentsMigrated++;
                }
                else if (name.Equals("dossier.md", StringComparison.OrdinalIgnoreCase))
                {
                    workItem.Dossier = File.ReadAllText(file);
                }
                else
                {
                    _report.Unmapped.Add($"Feature '{feature.Name}': {name} was not migrated.");
                }
            }
        }
        else
        {
            _report.Unmapped.Add($"Feature '{feature.Name}': artifact folder not found.");
        }

        db.Features.Add(migrated);
        db.SaveChanges();
        _report.FeaturesMigrated++;
        return true;
    }

    private string? ArtifactFolder(SystemCentralProject project, DevCraftFeature feature)
    {
        var central = Path.Combine(profileDirectory, "features", feature.FolderName);
        if (Directory.Exists(central))
        {
            return central;
        }

        return project.WorkingCopies.Select(c => Path.Combine(c.Path, ".devcraft", "features", feature.FolderName)).FirstOrDefault(Directory.Exists);
    }

    private V2.FeatureStatus MapStatus(string status, string featureName)
    {
        if (status.Equals("Review", StringComparison.OrdinalIgnoreCase))
        {
            return V2.FeatureStatus.Approval;
        }

        if (Enum.TryParse<V2.FeatureStatus>(status, ignoreCase: true, out var parsed))
        {
            return parsed;
        }

        _report.Unmapped.Add($"Feature '{featureName}': status '{status}' has no Version 2 match; set to Discovery.");
        return V2.FeatureStatus.Discovery;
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
