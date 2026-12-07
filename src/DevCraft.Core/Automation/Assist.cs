using System.Text;
using DevCraft.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Core.Automation;

/// <summary>What an AI Assistance session is about (R11.1).</summary>
public enum AssistTargetType
{
    Project,
    Repo,
    WorkItem,
    Feature,
    Situation,
    LogEntry,
    Summary,
    Person,
}

public sealed record AssistContext(string DisplayName, string Text);

/// <summary>
/// The launch context of an assist prompt (R11.4, CL-018): identifying fields and API links only. Descriptions,
/// documents and log text are never inlined; the agent fetches what it needs.
/// </summary>
public static class AssistContextBuilder
{
    public static AssistContext? Build(DevCraftDbContext db, AssistTargetType type, Guid? id, string baseUrl, string profileFolder)
    {
        var api = baseUrl.TrimEnd('/');
        var text = new StringBuilder("## Launch context\n\n");
        string name;
        switch (type)
        {
            case AssistTargetType.Situation:
                name = "Situational Awareness";
                text.AppendLine("The operator is asking about their situational awareness as a whole.");
                text.AppendLine($"- Log entries: `{api}/api/sa-log` — search with `{api}/api/sa-log?contains=<text>&from=<date>&to=<date>`");
                text.AppendLine($"- Summaries: `{api}/api/summaries` (same `contains`, `from`, `to`)");
                text.AppendLine($"- People: `{api}/api/people`");
                break;
            case AssistTargetType.Project when id is { } projectId:
                var project = db.Projects.AsNoTracking().FirstOrDefault(p => p.Id == projectId);
                if (project is null) return null;
                name = project.Name;
                text.AppendLine($"- Project: {project.Name} (`{project.Id}`)");
                text.AppendLine($"- Project: `{api}/api/projects/{project.Id}`");
                text.AppendLine($"- Repos: `{api}/api/repos` (those with projectId `{project.Id}`)");
                text.AppendLine($"- Work Items and Features: `{api}/api/board`");
                text.AppendLine($"- Library: `{api}/api/library/standards`, `{api}/api/library/architectures`, `{api}/api/library/governance`");
                break;
            case AssistTargetType.Repo when id is { } repoId:
                var repo = db.Repos.AsNoTracking().Include(r => r.RepoGroup).Include(r => r.Project).FirstOrDefault(r => r.Id == repoId);
                if (repo is null) return null;
                name = repo.FolderName;
                text.AppendLine($"- Repo: {repo.FolderName} (`{repo.Id}`)");
                text.AppendLine($"- Repo: `{api}/api/repos/{repo.Id}`");
                text.AppendLine($"- Project: {repo.Project.Name} — `{api}/api/projects/{repo.ProjectId}`");
                if (repo.RepoGroup is { } group)
                {
                    text.AppendLine($"- Repo Group: {group.Name} — `{api}/api/repo-groups/{group.Id}`");
                    text.AppendLine($"- Working copy: `{Path.Combine(group.Path, repo.FolderName)}`{(repo.Missing ? " (missing at the last scan)" : "")}");
                }
                break;
            case AssistTargetType.WorkItem when id is { } workItemId:
                var workItem = db.WorkItems.AsNoTracking().FirstOrDefault(w => w.Id == workItemId);
                if (workItem is null) return null;
                name = $"#{workItem.Number} {workItem.Name}";
                text.AppendLine($"- Work Item: #{workItem.Number} {workItem.Name} (`{workItem.Id}`)");
                text.AppendLine($"- Work Item: `{api}/api/workitems/{workItem.Id}`");
                if (!string.IsNullOrWhiteSpace(workItem.ExternalUrl)) text.AppendLine($"- Ticket: {workItem.ExternalUrl}");
                foreach (var featureId in db.Features.AsNoTracking().Where(f => f.WorkItemId == workItem.Id).Select(f => f.Id))
                {
                    text.AppendLine($"- Feature: `{api}/api/features/{featureId}` (bounded start: `{api}{FeatureReads.FeatureReadRoutes.Bootstrap(featureId)}`; full context: `{api}/api/features/{featureId}/context`)");
                }
                break;
            case AssistTargetType.Feature when id is { } featureKey:
                var feature = db.Features.AsNoTracking().FirstOrDefault(f => f.Id == featureKey);
                if (feature is null) return null;
                name = feature.Name;
                text.AppendLine($"- Feature: {feature.Name} (`{feature.Id}`), status {feature.Status}{(string.IsNullOrWhiteSpace(feature.Branch) ? "" : $", branch `{feature.Branch}`")}");
                text.AppendLine($"- Feature: `{api}/api/features/{feature.Id}`");
                text.AppendLine($"- Bootstrap (bounded start, manifest, log index and handoff links): `{api}{FeatureReads.FeatureReadRoutes.Bootstrap(feature.Id)}`");
                text.AppendLine($"- Context (documents, log, work item, project, library; unbounded): `{api}/api/features/{feature.Id}/context`");
                text.AppendLine($"- Work Item: `{api}/api/workitems/{feature.WorkItemId}`");
                text.AppendLine($"- Project: `{api}/api/projects/{feature.ProjectId}`");
                break;
            case AssistTargetType.LogEntry when id is { } entryId:
                var entry = db.SALogEntries.AsNoTracking().FirstOrDefault(e => e.Id == entryId);
                if (entry is null) return null;
                name = $"log entry of {entry.LogDate:yyyy-MM-dd}";
                text.AppendLine($"- Log entry (`{entry.Id}`) of {entry.LogDate:yyyy-MM-dd HH:mm} UTC, {entry.ContextType}: `{api}/api/sa-log/{entry.Id}`");
                text.AppendLine($"- Other entries: `{api}/api/sa-log?contains=<text>&from=<date>&to=<date>`");
                break;
            case AssistTargetType.Summary when id is { } summaryId:
                var summary = db.LogSummaries.AsNoTracking().FirstOrDefault(s => s.Id == summaryId);
                if (summary is null) return null;
                name = $"{summary.SummaryType} summary";
                text.AppendLine($"- {summary.SummaryType} summary (`{summary.Id}`): `{api}/api/summaries/{summary.Id}`");
                text.AppendLine($"- What it rolled up: `{api}/api/sa-log?summaryId={summary.Id}` and `{api}/api/summaries?summaryId={summary.Id}`");
                break;
            case AssistTargetType.Person when id is { } personId:
                var person = db.People.AsNoTracking().FirstOrDefault(p => p.Id == personId);
                if (person is null) return null;
                name = $"{person.FirstName} {person.LastName}".Trim();
                text.AppendLine($"- Person: {name} (`{person.Id}`): `{api}/api/people/{person.Id}`");
                text.AppendLine($"- Mentions: `{api}/api/sa-log?contains={Uri.EscapeDataString(person.FirstName)}`");
                break;
            default:
                return null;
        }

        text.AppendLine().AppendLine($"Fetch these when you need them (see {Path.Combine(profileFolder, ApiReferenceWriter.FileName)}); nothing is copied here.");
        return new AssistContext(name, text.ToString().ReplaceLineEndings("\n"));
    }
}

/// <summary>The folder an assist session starts in (R11.5, CL-019).</summary>
public static class AssistWorkingDirectory
{
    public static string Resolve(DevCraftDbContext db, AssistTargetType type, Guid? id, string dataFolder, Guid launchId)
    {
        var folder = id is { } key ? Local(db, type, key) : null;
        if (folder is not null)
        {
            return folder;
        }

        var scratch = Path.Combine(dataFolder, "work", "assist", launchId.ToString("N"));
        return scratch;
    }

    private static string? Local(DevCraftDbContext db, AssistTargetType type, Guid id)
    {
        Guid? projectId;
        switch (type)
        {
            case AssistTargetType.Repo:
                var repo = db.Repos.AsNoTracking().Include(r => r.RepoGroup).FirstOrDefault(r => r.Id == id);
                if (repo is null) return null;
                var copy = WorkingCopy(repo);
                if (copy is not null) return copy;
                projectId = repo.ProjectId;
                break;
            case AssistTargetType.Project:
                projectId = id;
                break;
            case AssistTargetType.Feature:
                var feature = db.Features.AsNoTracking().Include(f => f.Repo).ThenInclude(r => r!.RepoGroup).FirstOrDefault(f => f.Id == id);
                if (feature?.Repo is { } featureRepo && WorkingCopy(featureRepo) is { } featureCopy) return featureCopy;
                projectId = feature?.ProjectId;
                break;
            case AssistTargetType.WorkItem:
                projectId = db.Features.AsNoTracking().Where(f => f.WorkItemId == id).Select(f => (Guid?)f.ProjectId).FirstOrDefault();
                break;
            default:
                return null;
        }

        if (projectId is null) return null;
        return db.Repos.AsNoTracking().Include(r => r.RepoGroup)
            .Where(r => r.ProjectId == projectId && r.RepoGroupId != null)
            .AsEnumerable()
            .OrderBy(r => r.FolderName, StringComparer.Ordinal)
            .Select(WorkingCopy)
            .FirstOrDefault(p => p is not null);
    }

    private static string? WorkingCopy(Domain.Repo repo) =>
        repo.RepoGroup is { } group && Directory.Exists(Path.Combine(group.Path, repo.FolderName)) ? Path.Combine(group.Path, repo.FolderName) : null;
}

/// <summary>The assist prompt, in its fixed order (R11.4): preamble, launch context, then the operator's question.</summary>
public static class AssistPrompt
{
    public static string Build(string preamble, string context, string question) =>
        $"# DevCraft AI Assistance\n\n{preamble.Trim()}\n\n{context.Trim()}\n\nThe operator is in this session with you and will answer your questions here.\n\n## Operator starting prompt:\n\n{question.ReplaceLineEndings("\n").Trim()}\n";
}

/// <summary>Opens an AI Assistance session (R11.3). DevCraft does not track it after the window opens (R11.8).</summary>
public interface IAssistLauncher
{
    void Launch(AgentLaunch launch);
}

/// <summary>Opens the session in the operator's chosen terminal through the shared launcher.</summary>
public sealed class ShellAssistLauncher(ShellAgentLauncher launcher) : IAssistLauncher
{
    public void Launch(AgentLaunch launch) => launcher.StartAssist(launch);
}
