using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Core.Migration;

public sealed class V1ImportReport
{
    public string ProfileFolder { get; init; } = "";
    public int ProjectsAdded { get; set; }
    public int GroupsAdded { get; set; }
    public int ReposAdded { get; set; }
    public int FeaturesAdded { get; set; }
    public int FeaturesSkipped { get; set; }
    public int WorkItemsAdded { get; set; }
    public int DocumentsAdded { get; set; }
    public int AttachmentsAdded { get; set; }
    public int BinaryFilesSkipped { get; set; }
    public List<string> Notes { get; } = [];
    public List<string> Errors { get; } = [];
}

/// <summary>
/// Imports Version 1 projects, their working copies and their features (DB-14 to DB-16). Projects come from the
/// profile's <c>features/projects.json</c>; features also come from each working copy's <c>.devcraft/configure.json</c>.
/// Each feature gets its own Work Item filled from its feature folder, and every text file in that folder is attached
/// to the Feature. Nothing in Version 1 is changed, and a second run adds nothing.
/// </summary>
public sealed class V1ProjectImporter(DevCraftDbContext db, string? homeFolder = null)
{
    private const long MaxFileBytes = 4 * 1024 * 1024;

    private static readonly Dictionary<string, FileType> WorkflowFiles = new(StringComparer.OrdinalIgnoreCase)
    {
        ["spec.md"] = FileType.Spec,
        ["research.md"] = FileType.Research,
        ["tasks.md"] = FileType.Tasks,
        ["analysis.md"] = FileType.Analysis,
        ["issues.md"] = FileType.Issues,
        ["results.md"] = FileType.Results,
    };

    private static readonly HashSet<string> TextExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".md", ".markdown", ".txt", ".json", ".yml", ".yaml", ".csv", ".tsv", ".xml", ".html", ".htm", ".log", ".sql",
        ".cs", ".ts", ".js", ".cjs", ".mjs", ".py", ".sh", ".ps1", ".css", ".scss", ".toml", ".ini", "",
    };

    private readonly string _home = homeFolder ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    public V1ImportReport Import(string profileFolder)
    {
        var report = new V1ImportReport { ProfileFolder = profileFolder };
        var indexPath = Path.Combine(profileFolder, "features", "projects.json");
        if (!File.Exists(indexPath))
        {
            report.Errors.Add($"No Version 1 projects index (features/projects.json) in {profileFolder}.");
            return report;
        }

        List<V1Project> projects;
        try
        {
            projects = V1Index.ReadProjects(indexPath);
        }
        catch (JsonException exception)
        {
            report.Errors.Add($"features/projects.json could not be read: {exception.Message}");
            return report;
        }

        var nextNumber = (db.WorkItems.Max(w => (int?)w.Number) ?? 0) + 1;
        foreach (var source in projects)
        {
            var project = FindOrAddProject(source, report);
            foreach (var copy in source.WorkingCopies)
            {
                AddRepo(project, copy, report);
            }

            db.SaveChanges();
            foreach (var feature in MergeFeatures(source, report))
            {
                if (ImportFeature(project, source, feature, nextNumber, profileFolder, report))
                {
                    nextNumber++;
                }
            }
        }

        db.SaveChanges();
        return report;
    }

    private Project FindOrAddProject(V1Project source, V1ImportReport report)
    {
        var id = StableId(source.Key);
        var remote = NormalizeRemote(source.Remote);
        var project = db.Projects.Find(id)
                      ?? (remote.Length > 0 ? db.Projects.AsEnumerable().FirstOrDefault(p => SameRemote(p.RemoteRepoUrl, remote)) : null)
                      ?? db.Projects.AsEnumerable().FirstOrDefault(p => string.Equals(p.Name.Trim(), source.Name.Trim(), StringComparison.OrdinalIgnoreCase));
        if (project is not null)
        {
            FillBlankRemote(project, remote);
            return project;
        }

        // A V1 index remote that is not a repository address is never stored (security review L1); the Project starts blank.
        var stored = remote.Length > 0 && Git.StoredRemoteUrl.IsRepositoryAddress(remote) ? Git.StoredRemoteUrl.Clean(remote) : "";
        project = new Project { Id = id, Name = source.Name, RemoteRepoUrl = stored };
        var devcraft = source.WorkingCopies.Select(c => Path.Combine(c, ".devcraft")).FirstOrDefault(Directory.Exists);
        if (devcraft is not null)
        {
            project.Architecture = ReadIfExists(devcraft, "ARCH.md") ?? project.Architecture;
            project.Discovery = ReadIfExists(devcraft, "DISCOVERY.md") ?? project.Discovery;
            project.Theme = ReadIfExists(devcraft, "THEME.md") ?? project.Theme;
            project.Design = ReadIfExists(devcraft, "DESIGN.md") ?? project.Design;
            project.Model = ReadIfExists(devcraft, "MODEL.md") ?? project.Model;
            project.Governance = ReadIfExists(devcraft, "GOV.md") ?? project.Governance;
        }

        db.Projects.Add(project);
        report.ProjectsAdded++;
        return project;
    }

    /// <summary>A working copy becomes a Repo in the Repo Group of its containing folder.</summary>
    private void AddRepo(Project project, string copyPath, V1ImportReport report)
    {
        var full = Path.GetFullPath(Expand(copyPath)).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var parent = Path.GetDirectoryName(full);
        if (string.IsNullOrEmpty(parent))
        {
            report.Notes.Add($"Working copy {copyPath} has no containing folder; skipped.");
            return;
        }

        var group = db.RepoGroups.Local.Concat(db.RepoGroups.AsEnumerable()).FirstOrDefault(g => SamePath(g.Path, parent));
        if (group is null)
        {
            group = new RepoGroup
            {
                Name = Path.GetFileName(parent),
                Path = parent,
                SortOrder = (db.RepoGroups.Local.Concat(db.RepoGroups.AsEnumerable()).Max(g => (int?)g.SortOrder) ?? 0) + 1,
            };
            db.RepoGroups.Add(group);
            report.GroupsAdded++;
        }

        var folder = Path.GetFileName(full);
        var exists = db.Repos.Local.Any(r => r.ProjectId == project.Id && (r.RepoGroup == group || r.RepoGroupId == group.Id) && r.FolderName == folder)
                     || db.Repos.Any(r => r.ProjectId == project.Id && r.RepoGroupId == group.Id && r.FolderName == folder);
        if (exists)
        {
            return;
        }

        db.Repos.Add(new Repo { Project = project, RepoGroup = group, FolderName = folder });
        report.ReposAdded++;
    }

    /// <summary>Features from the index and every working copy's configuration, matched by folder (DB-14).</summary>
    private static List<V1Feature> MergeFeatures(V1Project source, V1ImportReport report)
    {
        var merged = source.Features.ToDictionary(f => f.FolderName, StringComparer.OrdinalIgnoreCase);
        foreach (var copy in source.WorkingCopies)
        {
            var configuration = Path.Combine(copy, ".devcraft", "configure.json");
            if (!File.Exists(configuration))
            {
                continue;
            }

            List<V1Feature> repoFeatures;
            try
            {
                repoFeatures = V1Index.ReadRepoFeatures(configuration);
            }
            catch (JsonException exception)
            {
                report.Notes.Add($"{configuration} could not be read: {exception.Message}");
                continue;
            }

            foreach (var repo in repoFeatures)
            {
                if (merged.TryGetValue(repo.FolderName, out var central))
                {
                    // The repository owns name, work item and branch; projects.json owns status.
                    merged[repo.FolderName] = repo with
                    {
                        Status = central.Status ?? repo.Status,
                        Description = string.IsNullOrWhiteSpace(repo.Description) ? central.Description : repo.Description,
                    };
                }
                else
                {
                    merged[repo.FolderName] = repo;
                }
            }
        }

        return [.. merged.Values];
    }

    private bool ImportFeature(Project project, V1Project source, V1Feature feature, int number, string profileFolder, V1ImportReport report)
    {
        var featureId = StableId(feature.FolderName);
        if (db.Features.Any(f => f.Id == featureId))
        {
            report.FeaturesSkipped++;
            return false;
        }

        var files = FolderFiles(profileFolder, source, feature.FolderName);
        if (files.Count == 0)
        {
            report.Notes.Add($"Feature '{feature.Name}': no feature folder was found.");
        }

        var spec = files.TryGetValue("spec.md", out var specFile) ? Read(specFile) : null;
        var fields = spec is null ? SpecFields.Empty : SpecFields.Read(spec);
        var status = MapStatus(feature.Status, feature.Name, report);
        var url = FirstText(fields.Url, feature.ExternalReference);
        var item = new WorkItem
        {
            Number = number,
            Name = FirstText(fields.Title, feature.WorkItemTitle, feature.Name)!,
            Description = FirstText(fields.Overview, fields.Summary, feature.Description),
            RepoSteps = fields.ReproSteps,
            AcceptanceCriteria = fields.AcceptanceCriteria,
            System = SystemOf(fields.Source, url),
            ExternalId = FirstText(fields.Id, feature.WorkItemId),
            ExternalUrl = url,
            Status = status == FeatureStatus.Complete ? WorkItemStatus.Complete : status == FeatureStatus.Canceled ? WorkItemStatus.Canceled : WorkItemStatus.InProgress,
            AutomationLevel = AutomationLevel.None,
        };
        item.Projects.Add(Workflow.WorkItemProjectLinkFactory.Create(db, item.Id, project.Id, writes: true));

        var imported = new Feature
        {
            Id = featureId,
            Name = feature.Name,
            Description = FirstText(feature.Description, fields.Summary, fields.Overview) ?? "",
            Status = status,
            Branch = feature.Branch,
            ProjectId = project.Id,
            WorkItem = item,
        };

        foreach (var (relative, path) in files.OrderBy(f => f.Key, StringComparer.OrdinalIgnoreCase))
        {
            var text = Read(path);
            if (text is null)
            {
                report.BinaryFilesSkipped++;
                continue;
            }

            if (WorkflowFiles.TryGetValue(relative, out var type))
            {
                imported.Docs.Add(new FeatureDoc { Type = type, Contents = text });
                report.DocumentsAdded++;
            }
            else if (IsDossier(relative) && item.Dossier is null)
            {
                item.Dossier = text;
                imported.Docs.Add(new FeatureDoc { Type = FileType.WorkItemDossier, Contents = text });
                report.DocumentsAdded++;
            }
            else
            {
                imported.Docs.Add(new FeatureDoc { Type = FileType.Attachment, FileName = relative, Contents = text });
                report.AttachmentsAdded++;
            }
        }

        db.Features.Add(imported);
        db.SaveChanges();
        report.FeaturesAdded++;
        report.WorkItemsAdded++;
        return true;
    }

    /// <summary>
    /// The feature's files by path inside its folder, from system storage and every repository copy; system storage
    /// wins when a file is in both (DB-15).
    /// </summary>
    private static Dictionary<string, string> FolderFiles(string profileFolder, V1Project source, string folderName)
    {
        var files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var folders = new[] { Path.Combine(profileFolder, "features", folderName) }
            .Concat(source.WorkingCopies.Select(c => Path.Combine(c, ".devcraft", "features", folderName)));
        foreach (var folder in folders.Where(Directory.Exists))
        {
            foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
            {
                var relative = Path.GetRelativePath(folder, file).Replace('\\', '/');
                files.TryAdd(relative, file);
            }
        }

        return files;
    }

    private static bool IsDossier(string relative) =>
        !relative.Contains('/')
        && (relative.Equals("dossier.md", StringComparison.OrdinalIgnoreCase)
            || relative.EndsWith("-dossier.md", StringComparison.OrdinalIgnoreCase)
            || relative.Equals("work-item.md", StringComparison.OrdinalIgnoreCase));

    /// <summary>The file's text, or null for a binary or oversized file.</summary>
    private static string? Read(string path)
    {
        var info = new FileInfo(path);
        if (info.Length > MaxFileBytes || !TextExtensions.Contains(info.Extension))
        {
            return null;
        }

        var bytes = File.ReadAllBytes(path);
        if (Array.IndexOf(bytes, (byte)0) >= 0)
        {
            return null;
        }

        try
        {
            return new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes).TrimStart('﻿');
        }
        catch (DecoderFallbackException)
        {
            return null;
        }
    }

    private static string? ReadIfExists(string folder, string file)
    {
        var path = Path.Combine(folder, file);
        return File.Exists(path) ? File.ReadAllText(path) : null;
    }

    private static FeatureStatus MapStatus(string? status, string featureName, V1ImportReport report)
    {
        if (string.IsNullOrWhiteSpace(status))
        {
            return FeatureStatus.Discovery;
        }

        if (status.Equals("Review", StringComparison.OrdinalIgnoreCase))
        {
            return FeatureStatus.Approval;
        }

        if (Enum.TryParse<FeatureStatus>(status.Replace(" ", ""), ignoreCase: true, out var parsed))
        {
            return parsed;
        }

        report.Notes.Add($"Feature '{featureName}': status '{status}' has no Version 2 match; set to Discovery.");
        return FeatureStatus.Discovery;
    }

    public static WorkItemSystem SystemOf(string? source, string? url)
    {
        switch (source?.Trim().ToLowerInvariant())
        {
            case "trello": return WorkItemSystem.Trello;
            case "jira": return WorkItemSystem.Jira;
            case "ado" or "azure devops" or "azure boards": return WorkItemSystem.ADO;
        }

        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            return WorkItemSystem.AdHoc;
        }

        var host = uri.Host.ToLowerInvariant();
        if (host.EndsWith("trello.com", StringComparison.Ordinal))
        {
            return WorkItemSystem.Trello;
        }

        if (host.EndsWith("atlassian.net", StringComparison.Ordinal))
        {
            return WorkItemSystem.Jira;
        }

        return host.EndsWith("dev.azure.com", StringComparison.Ordinal) || host.EndsWith("visualstudio.com", StringComparison.Ordinal)
            ? WorkItemSystem.ADO
            : WorkItemSystem.CustomUrl;
    }

    private static string? FirstText(params string?[] values) => values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v))?.Trim();

    private string Expand(string path) =>
        path == "~" ? _home
        : path.StartsWith("~/", StringComparison.Ordinal) || path.StartsWith("~\\", StringComparison.Ordinal) ? Path.Combine(_home, path[2..])
        : path;

    private bool SamePath(string? a, string b)
    {
        if (string.IsNullOrWhiteSpace(a))
        {
            return false;
        }

        var comparison = OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        static string Trim(string p) => p.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return string.Equals(Trim(Path.GetFullPath(Expand(a))), Trim(Path.GetFullPath(b)), comparison);
    }

    /// <summary>
    /// Fills a blank remote through the shared refresh rules, fed with the V1 index remote (no Git read); a stored value is
    /// never overwritten (WI-151 R6, AN-14).
    /// </summary>
    private void FillBlankRemote(Project project, string remote)
    {
        if (remote.Length == 0 || !string.IsNullOrWhiteSpace(project.RemoteRepoUrl))
        {
            return;
        }

        var others = db.Projects.Local.Where(p => p.Id != project.Id).Select(p => new Git.ProjectRemote(p.Name, p.RemoteRepoUrl)).ToList();
        var outcome = new Git.RemoteRefreshDecision().Decide(project.RemoteRepoUrl ?? "", [Git.OriginResult.Found(remote)], others);
        if (outcome.Changes)
        {
            project.RemoteRepoUrl = outcome.StoredValue;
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

    private static bool SameRemote(string? a, string b) => Git.RemoteUrl.SameRepository(a, b);

    /// <summary>The Version 1 ID when it is a GUID, otherwise a GUID derived from it, so reruns find the same row.</summary>
    public static Guid StableId(string value) =>
        Guid.TryParse(value, out var id) ? id : new Guid(MD5.HashData(Encoding.UTF8.GetBytes(value)));
}

internal sealed record V1Project(string Key, string Name, string? Remote, List<string> WorkingCopies, List<V1Feature> Features);

internal sealed record V1Feature(
    string Name,
    string FolderName,
    string? Description,
    string? Status,
    string? ExternalReference,
    string? WorkItemId,
    string? WorkItemTitle,
    string? Branch);

/// <summary>Reads Version 1 indexes leniently: kebab-case (projects.json) or PascalCase (repository configure.json).</summary>
internal static class V1Index
{
    public static List<V1Project> ReadProjects(string path)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        var projects = new List<V1Project>();
        foreach (var project in Array(document.RootElement, "projects"))
        {
            var name = Text(project, "name") ?? "";
            var key = Text(project, "id", "project-key", "ProjectKey") ?? name;
            if (string.IsNullOrWhiteSpace(name))
            {
                continue;
            }

            var copies = Array(project, "working-copies", "WorkingCopies")
                .Select(c => c.ValueKind == JsonValueKind.String ? c.GetString() : Text(c, "path"))
                .Where(p => !string.IsNullOrWhiteSpace(p))
                .Select(p => p!)
                .ToList();
            var features = Array(project, "features").Select(Feature).Where(f => f is not null).Select(f => f!).ToList();
            projects.Add(new V1Project(key, name, Text(project, "repo-remote", "repository-remote", "RepositoryRemote"), copies, features));
        }

        return projects;
    }

    public static List<V1Feature> ReadRepoFeatures(string path)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        return Array(document.RootElement, "features").Select(Feature).Where(f => f is not null).Select(f => f!).ToList();
    }

    private static V1Feature? Feature(JsonElement feature)
    {
        var folder = Text(feature, "folder-name", "FolderName");
        var name = Text(feature, "feature-name", "name", "Name");
        if (string.IsNullOrWhiteSpace(folder) || string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        return new V1Feature(
            name,
            folder,
            Text(feature, "description", "short-description", "ShortDescription"),
            Text(feature, "status", "Status"),
            Text(feature, "external-reference", "ExternalReference"),
            Text(feature, "work-item-id", "WorkItemId"),
            Text(feature, "work-item-title", "WorkItemTitle"),
            Text(feature, "branch", "Branch"));
    }

    private static IEnumerable<JsonElement> Array(JsonElement element, params string[] names)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            return [];
        }

        foreach (var property in element.EnumerateObject())
        {
            if (names.Any(n => property.Name.Equals(n, StringComparison.OrdinalIgnoreCase)) && property.Value.ValueKind == JsonValueKind.Array)
            {
                return property.Value.EnumerateArray().ToList();
            }
        }

        return [];
    }

    private static string? Text(JsonElement element, params string[] names)
    {
        foreach (var property in element.EnumerateObject())
        {
            if (names.Any(n => property.Name.Equals(n, StringComparison.OrdinalIgnoreCase)) && property.Value.ValueKind == JsonValueKind.String)
            {
                var value = property.Value.GetString();
                return string.IsNullOrWhiteSpace(value) ? null : value;
            }
        }

        return null;
    }
}
