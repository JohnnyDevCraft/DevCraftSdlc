using System.Text.Json.Serialization;

namespace DevCraft.Core.ManagerSync.Dtos;

/// <summary>What Manager receives for a Repo (Research T7); the cleanup error is redacted (R18).</summary>
public sealed record RepoDto(
    [property: JsonPropertyName("project_source_id")] string ProjectSourceId,
    [property: JsonPropertyName("repo_group_source_id")] string? RepoGroupSourceId,
    [property: JsonPropertyName("folder_name")] string FolderName,
    [property: JsonPropertyName("missing")] bool Missing,
    [property: JsonPropertyName("cleanup_status")] string CleanupStatus,
    [property: JsonPropertyName("cleanup_error")] string? CleanupError,
    [property: JsonPropertyName("cleanup_at")] string? CleanupAt,
    [property: JsonPropertyName("cleanup_feature_source_id")] string? CleanupFeatureSourceId);
