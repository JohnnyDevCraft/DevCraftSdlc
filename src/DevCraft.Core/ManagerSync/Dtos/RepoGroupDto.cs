using System.Text.Json.Serialization;

namespace DevCraft.Core.ManagerSync.Dtos;

/// <summary>What Manager receives for a Repo Group (R18): the local path is never sent.</summary>
public sealed record RepoGroupDto(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("for_prs")] bool ForPrs,
    [property: JsonPropertyName("sort_order")] int SortOrder);
