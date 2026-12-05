using System.Text.Json.Serialization;

namespace DevCraft.Core.ManagerSync.Dtos;

/// <summary>What Manager receives for a Feature (Research T7); the pull request URL has no user information (R18).</summary>
public sealed record FeatureDto(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("description")] string Description,
    [property: JsonPropertyName("start_date")] string StartDate,
    [property: JsonPropertyName("complete_date")] string? CompleteDate,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("branch")] string? Branch,
    [property: JsonPropertyName("repo_source_id")] string? RepoSourceId,
    [property: JsonPropertyName("project_source_id")] string ProjectSourceId,
    [property: JsonPropertyName("work_item_source_id")] string WorkItemSourceId,
    [property: JsonPropertyName("is_active")] bool IsActive,
    [property: JsonPropertyName("run_requested")] bool RunRequested,
    [property: JsonPropertyName("pull_request_url")] string? PullRequestUrl,
    [property: JsonPropertyName("status_changed_at")] string StatusChangedAt);
