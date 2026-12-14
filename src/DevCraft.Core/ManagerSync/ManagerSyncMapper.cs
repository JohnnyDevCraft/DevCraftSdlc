using System.Globalization;
using DevCraft.Core.Domain;
using DevCraft.Core.ManagerSync.Dtos;
using DevCraft.Core.Workflow;

namespace DevCraft.Core.ManagerSync;

/// <summary>
/// Projects local entities to the allowlisted Manager DTOs (R17, R18): URL credentials and token query parameters stripped,
/// <c>LastError</c> and <c>CleanupError</c> redacted, secrets masked in log content and document contents, timestamps
/// stamped UTC with <c>Z</c>, GUIDs lowercase, enums by name.
/// </summary>
public sealed class ManagerSyncMapper(ManagerErrorRedactor redactor)
{
    private const string TimestampFormat = "yyyy-MM-dd'T'HH:mm:ss.ffffff'Z'";

    public ProjectDto Map(Project project)
    {
        var remote = ManagerSyncContentRedactor.CleanUrl(project.RemoteRepoUrl);
        var blank = string.IsNullOrWhiteSpace(remote);
        return new(
            project.Name,
            project.Description,
            blank ? null : remote,
            project.Architecture,
            project.Discovery,
            project.Theme,
            project.Design,
            project.Standards,
            project.Model,
            project.Governance,
            // Only an opted-in Project without a remote says so (WI-151 R18); every other payload stays as it was (R25).
            blank && project.SyncWithoutRemote ? true : null);
    }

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
        ManagerSyncContentRedactor.CleanUrl(item.ExternalUrl),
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
        // Manager's limit in code points; the stored name is kept whole (WI-151 R23).
        ManagerNameLimit.Shorten(feature.Name, ManagerSyncLimits.FeatureName),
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
        ManagerSyncContentRedactor.CleanUrl(feature.PullRequestUrl),
        Timestamp(feature.StatusChangedAt));

    /// <summary>The contents are redacted, and <c>content_hash</c> is taken over the redacted text that is sent.</summary>
    public FeatureDocDto Map(FeatureDoc doc)
    {
        var contents = ManagerSyncContentRedactor.RedactText(doc.Contents) ?? "";
        return new(Id(doc.FeatureId), doc.Type.ToString(), doc.FileName, contents, ManagerSyncCanonicalJson.ContentHash(contents));
    }

    public FeatureLogDto Map(FeatureLog log) => new(
        Id(log.FeatureId),
        log.Type.ToString(),
        log.Status.ToString(),
        ManagerSyncContentRedactor.RedactText(log.Content),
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
