using System.Globalization;
using DevCraft.Core.Domain;
using DevCraft.Core.ManagerSync.Dtos;
using DevCraft.Core.Secrets;
using DevCraft.Core.Workflow;

namespace DevCraft.Core.ManagerSync;

/// <summary>
/// Projects local entities to the allowlisted Manager DTOs (R17, R18): URL credentials stripped, <c>LastError</c> and
/// <c>CleanupError</c> redacted, timestamps stamped UTC with <c>Z</c>, GUIDs lowercase, enums by name.
/// </summary>
public sealed class ManagerSyncMapper(ManagerErrorRedactor redactor)
{
    private const string TimestampFormat = "yyyy-MM-dd'T'HH:mm:ss.ffffff'Z'";

    public ProjectDto Map(Project project) => new(
        project.Name,
        project.Description,
        UrlCredentials.StripFromUrl(project.RemoteRepoUrl),
        project.Architecture,
        project.Discovery,
        project.Theme,
        project.Design,
        project.Standards,
        project.Model,
        project.Governance);

    public RepoGroupDto Map(RepoGroup group) => new(group.Name, group.ForPrs, group.SortOrder);

    public RepoDto Map(Repo repo) => new(
        Id(repo.ProjectId),
        Id(repo.RepoGroupId),
        repo.FolderName,
        repo.Missing,
        repo.CleanupStatus.ToString(),
        redactor.Redact(repo.CleanupError),
        Timestamp(repo.CleanupAt),
        Id(repo.CleanupFeatureId));

    public WorkItemDto Map(WorkItem item) => new(
        item.Number,
        item.Name,
        item.Description,
        item.RepoSteps,
        item.AcceptanceCriteria,
        item.System.ToString(),
        item.ExternalId,
        UrlCredentials.StripFromUrl(item.ExternalUrl),
        Timestamp(item.DateCreated),
        item.Status.ToString(),
        Timestamp(item.DateCompleted),
        item.AutomationLevel.ToString(),
        redactor.Redact(item.LastError),
        Timestamp(item.LastErrorAt),
        Timestamp(item.LastErrorDismissedAt));

    public WorkItemProjectDto Map(WorkItemProject link) => new(
        Id(link.WorkItemId),
        Id(link.ProjectId),
        link.Writes,
        link.AddedBy.ToString(),
        link.ChangedByAgent);

    public FeatureDto Map(Feature feature) => new(
        feature.Name,
        feature.Description,
        Timestamp(feature.StartDate),
        Timestamp(feature.CompleteDate),
        feature.Status.ToString(),
        feature.Branch,
        Id(feature.RepoId),
        Id(feature.ProjectId),
        Id(feature.WorkItemId),
        feature.IsActive,
        feature.RunRequested,
        UrlCredentials.StripFromUrl(feature.PullRequestUrl),
        Timestamp(feature.StatusChangedAt));

    public FeatureDocDto Map(FeatureDoc doc) => new(
        Id(doc.FeatureId),
        doc.Type.ToString(),
        doc.FileName,
        doc.Contents,
        ManagerSyncCanonicalJson.ContentHash(doc.Contents));

    public FeatureLogDto Map(FeatureLog log) => new(
        Id(log.FeatureId),
        log.Type.ToString(),
        log.Status.ToString(),
        log.Content,
        Timestamp(log.LogDate),
        AuthorName: "",
        AuthorType(log));

    /// <summary>Manager for remote input, then agent, then review agent; anything else was the operator.</summary>
    public static string AuthorType(FeatureLog log) =>
        log.Origin == LogAuthor.ManagerOrigin ? ManagerAuthorTypes.Manager
        : log.AgentId is not null ? ManagerAuthorTypes.Agent
        : log.ReviewAgentId is not null ? ManagerAuthorTypes.ReviewAgent
        : ManagerAuthorTypes.Operator;

    /// <summary>Lowercase hyphenated GUID; SQLite keeps them uppercase, so the column text is never sent.</summary>
    public static string Id(Guid id) => id.ToString("D");

    public static string? Id(Guid? id) => id is { } value ? Id(value) : null;

    /// <summary>
    /// UTC with microseconds and <c>Z</c>. Local values are stored as UTC without a kind marker, so an unspecified kind is
    /// taken as UTC; a local kind is converted.
    /// </summary>
    public static string Timestamp(DateTime value)
    {
        var utc = value.Kind switch
        {
            DateTimeKind.Local => value.ToUniversalTime(),
            DateTimeKind.Unspecified => DateTime.SpecifyKind(value, DateTimeKind.Utc),
            _ => value,
        };
        return utc.ToString(TimestampFormat, CultureInfo.InvariantCulture);
    }

    public static string? Timestamp(DateTime? value) => value is { } stamp ? Timestamp(stamp) : null;
}
