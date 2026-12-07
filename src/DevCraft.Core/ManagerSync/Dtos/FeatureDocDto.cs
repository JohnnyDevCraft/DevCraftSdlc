using System.Text.Json.Serialization;

namespace DevCraft.Core.ManagerSync.Dtos;

/// <summary>
/// What Manager receives for a Feature document of any type, <c>WorkItemDossier</c> included (R18). The contents travel
/// byte for byte after secrets are masked; <see cref="ContentHash"/> is the lowercase hex SHA-256 of the UTF-8 bytes sent,
/// which Manager checks.
/// </summary>
public sealed record FeatureDocDto(
    [property: JsonPropertyName("feature_source_id")] string FeatureSourceId,
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("file_name")] string? FileName,
    [property: JsonPropertyName("contents")] string Contents,
    [property: JsonPropertyName("content_hash")] string ContentHash);
