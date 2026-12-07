using System.Text.Json.Serialization;

namespace DevCraft.Core.ManagerSync.Dtos;

/// <summary>
/// What Manager receives for a Project (Research T7, R18): the seven markdown documents and the remote URL without user
/// information. Linked standards, architectures and governance are not sent.
/// </summary>
public sealed record ProjectDto(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("description")] string? Description,
    [property: JsonPropertyName("remote_repo_url")] string? RemoteRepoUrl,
    [property: JsonPropertyName("architecture")] string? Architecture,
    [property: JsonPropertyName("discovery")] string? Discovery,
    [property: JsonPropertyName("theme")] string? Theme,
    [property: JsonPropertyName("design")] string? Design,
    [property: JsonPropertyName("standards")] string? Standards,
    [property: JsonPropertyName("model")] string? Model,
    [property: JsonPropertyName("governance")] string? Governance);
