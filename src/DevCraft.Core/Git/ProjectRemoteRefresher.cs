using DevCraft.Core.Automation;
using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using DevCraft.Core.Logging;
using DevCraft.Core.Secrets;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace DevCraft.Core.Git;

/// <summary>
/// Refreshes a tracked Project's <see cref="Project.RemoteRepoUrl"/> from the origins of all its present working copies, in
/// every Repo Group (WI-151 R1 to R5, R7). Synchronous, so the tick, the link workflow and the scanner can all call it. The
/// caller saves. A failure is logged with URLs masked and returned as <see cref="RemoteRefreshOutcomeKind.Keep"/>: a refresh
/// never blocks Init or a rescan (R4).
/// </summary>
public sealed class ProjectRemoteRefresher(DevCraftDbContext db, ILocalGit git, IServiceActivityLog? log = null)
{
    private readonly RemoteRefreshDecision _decision = new();
    private readonly IServiceActivityLog _log = log ?? NullServiceActivityLog.Instance;

    /// <param name="project">A Project tracked by the context.</param>
    /// <param name="trigger">What started the refresh, for the service log (for example "Work Item Init").</param>
    public RemoteRefreshOutcome Refresh(Project project, string trigger = "Refresh")
    {
        RemoteRefreshOutcome outcome;
        try
        {
            var copies = WorkingCopies(project.Id).Select(git.Origin).ToList();
            outcome = _decision.Decide(project.RemoteRepoUrl ?? "", copies, OtherProjects(project.Id)) with { ProjectId = project.Id, ProjectName = project.Name };
        }
        catch (Exception exception)
        {
            _log.Log(LogLevel.Warning, "Projects", "remote-refresh",
                $"{trigger}: the remote of {project.Name} could not be refreshed and is kept: {UrlCredentials.MaskInText(exception.Message)}",
                relatedIds: new Dictionary<string, string> { ["projectId"] = project.Id.ToString() });
            var stored = project.RemoteRepoUrl ?? "";
            return new RemoteRefreshOutcome(RemoteRefreshOutcomeKind.Keep, stored, stored, [], null) { ProjectId = project.Id, ProjectName = project.Name };
        }

        if (outcome.Changes)
        {
            project.RemoteRepoUrl = outcome.StoredValue;
        }

        if (outcome.Reportable)
        {
            _log.Log(outcome.IsConflict || outcome.DuplicateOf is not null ? LogLevel.Warning : LogLevel.Information, "Projects", "remote-refresh",
                $"{trigger}: {outcome.Describe()}", relatedIds: new Dictionary<string, string> { ["projectId"] = project.Id.ToString() });
        }

        return outcome;
    }

    public IReadOnlyList<RemoteRefreshOutcome> Refresh(IEnumerable<Project> projects, string trigger = "Refresh") =>
        [.. projects.DistinctBy(p => p.Id).Select(p => Refresh(p, trigger))];

    private IEnumerable<string> WorkingCopies(Guid projectId)
    {
        var saved = db.Repos.Include(r => r.RepoGroup).Where(r => r.ProjectId == projectId && !r.Missing).ToList();
        var unsaved = db.Repos.Local.Where(r => r.ProjectId == projectId && !r.Missing && r.RepoGroup is not null);
        return saved.Concat(unsaved).DistinctBy(r => r.Id).Select(WorkingCopyAllocator.PathOf).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal);
    }

    private List<ProjectRemote> OtherProjects(Guid projectId)
    {
        var saved = db.Projects.AsNoTracking().Where(p => p.Id != projectId && p.RemoteRepoUrl != "").Select(p => new { p.Id, p.Name, p.RemoteRepoUrl }).ToList();
        var local = db.Projects.Local.Where(p => p.Id != projectId && !string.IsNullOrEmpty(p.RemoteRepoUrl)).Select(p => new { p.Id, p.Name, p.RemoteRepoUrl });
        return [.. local.Concat(saved).DistinctBy(p => p.Id).OrderBy(p => p.Name, StringComparer.Ordinal).Select(p => new ProjectRemote(p.Name, p.RemoteRepoUrl))];
    }
}
