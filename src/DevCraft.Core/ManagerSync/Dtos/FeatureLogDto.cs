using System.Text.Json.Serialization;

namespace DevCraft.Core.ManagerSync.Dtos;

/// <summary>
/// What Manager receives for a Feature log entry (R18): no agent ids, process id or agent name. <see cref="AuthorName"/>
/// is always empty; <see cref="AuthorType"/> is one of <see cref="ManagerSync.ManagerAuthorTypes"/>.
/// </summary>
public sealed record FeatureLogDto(
    [property: JsonPropertyName("feature_source_id")] string FeatureSourceId,
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("content")] string? Content,
    [property: JsonPropertyName("log_date")] string? LogDate,
    [property: JsonPropertyName("author_name")] string AuthorName,
    [property: JsonPropertyName("author_type")] string AuthorType);
