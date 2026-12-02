using DevCraft.Core.Automation;
using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Core.Git;

/// <summary>What a Repo Group scan found (R7.3).</summary>
public sealed class RepoScanReport
{
    public Guid GroupId { get; init; }
    public string Path { get; init; } = "";

    /// <summary>Repo records created by this scan.</summary>
    public List<string> AddedRepos { get; } = [];

    /// <summary>Repos linked to a Project that already existed.</summary>
    public List<string> LinkedRepos { get; } = [];

    public List<string> CreatedProjects { get; } = [];

    /// <summary>Repos with no <c>origin</c>, given a local-only Project (CL-013).</summary>
    public List<string> LocalOnlyRepos { get; } = [];

    /// <summary>Repo records whose folder is gone; they are kept and marked missing (CL-014).</summary>
    public List<string> Missing { get; } = [];

    /// <summary>Subfolders that are not git working copies.</summary>
    public List<string> Skipped { get; } = [];

    public List<string> Notes { get; } = [];

    public int Added => AddedRepos.Count;
    public int Linked => LinkedRepos.Count;
    public int ProjectsCreated => CreatedProjects.Count;
    public int LocalOnly => LocalOnlyRepos.Count;

    /// <summary>Repos that were already recorded in this group and are still there.</summary>
    public int Existing { get; set; }

    public string Summary() =>
        $"{Added} added ({Linked} linked, {ProjectsCreated} new projects, {LocalOnly} local only), {Existing} existing, {Missing.Count} missing, {Skipped.Count} skipped";
}

/// <summary>
/// Finds the git working copies directly inside a Repo Group folder and records each as a Repo linked to the Project
/// with the same origin, creating the Project when none matches (R7, CL-012 to CL-014).
/// </summary>
public sealed class RepoGroupScanner(DevCraftDbContext db, GitConfigOriginReader origins)
{
    public RepoGroupScanner(DevCraftDbContext db, IShellRunner shell)
        : this(db, new GitConfigOriginReader(shell))
    {
    }

    public async Task<RepoScanReport> ScanAsync(Guid groupId, CancellationToken cancellationToken = default)
    {
        var group = await db.RepoGroups.Include(g => g.Repos).SingleAsync(g => g.Id == groupId, cancellationToken);
        var root = WorkingCopyAllocator.ExpandHome(group.Path);
        var report = new RepoScanReport { GroupId = group.Id, Path = root };
        if (!Directory.Exists(root))
        {
            report.Notes.Add($"The folder {root} does not exist.");
            MarkMissing(group, report, present: []);
            await db.SaveChangesAsync(cancellationToken);
            return report;
        }

        var projects = await db.Projects.OrderBy(p => p.Name).ToListAsync(cancellationToken);
        var present = new HashSet<string>(OperatingSystem.IsLinux() ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase);
        foreach (var folder in Directory.EnumerateDirectories(root).Order(StringComparer.Ordinal))
        {
            var name = System.IO.Path.GetFileName(folder);
            if (!GitConfigOriginReader.IsWorkingCopy(folder))
            {
                report.Skipped.Add(name);
                continue;
            }

            present.Add(name);
            var existing = group.Repos.FirstOrDefault(r => present.Comparer.Equals(r.FolderName, name));
            if (existing is not null)
            {
                existing.Missing = false;
                report.Existing++;
                continue;
            }

            var origin = await origins.ReadAsync(folder, cancellationToken);
            var project = origin is null ? null : Match(projects, origin, report);
            if (project is not null)
            {
                report.LinkedRepos.Add(name);
            }
            else
            {
                project = new Project
                {
                    Name = origin is null ? name : RemoteUrl.RepositoryName(origin) ?? name,
                    RemoteRepoUrl = origin ?? "",
                };
                db.Projects.Add(project);
                projects.Add(project);
                report.CreatedProjects.Add(project.Name);
                if (origin is null)
                {
                    report.LocalOnlyRepos.Add(name);
                }
            }

            var repo = new Repo { Project = project, ProjectId = project.Id, RepoGroup = group, RepoGroupId = group.Id, FolderName = name };
            db.Repos.Add(repo); // relationship fix-up adds it to group.Repos
            report.AddedRepos.Add(name);
        }

        MarkMissing(group, report, present);
        await db.SaveChangesAsync(cancellationToken);
        return report;
    }

    private static Project? Match(List<Project> projects, string origin, RepoScanReport report)
    {
        var matches = projects.Where(p => RemoteUrl.SameRepository(p.RemoteRepoUrl, origin)).ToList();
        if (matches.Count > 1)
        {
            report.Notes.Add($"{origin} matches several Projects ({string.Join(", ", matches.Select(p => p.Name))}); linked to {matches[0].Name}.");
        }

        return matches.FirstOrDefault();
    }

    private static void MarkMissing(RepoGroup group, RepoScanReport report, HashSet<string> present)
    {
        foreach (var repo in group.Repos.Where(r => !present.Contains(r.FolderName)))
        {
            repo.Missing = true;
            report.Missing.Add(repo.FolderName);
        }
    }
}
