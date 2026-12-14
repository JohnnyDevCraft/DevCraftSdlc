using System.Text.Json.Serialization;

namespace DevCraft.Core.ManagerSync.Dtos;

/// <summary>
/// What Manager receives for a Project (Research T7, R18): the seven markdown documents and the remote URL without user
/// information. Linked standards, architectures and governance are not sent. A Project the operator opted in without a
/// remote carries <c>local_only: true</c> and no <c>remote_repo_url</c> (WI-151 R18); for every other Project
/// <see cref="LocalOnly"/> is null and not written, so its JSON and hash are unchanged (R25).
/// </summary>
public sealed record ProjectDto(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("description")] string? Description,
    [property: JsonPropertyName("remote_repo_url"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? RemoteRepoUrl,
    [property: JsonPropertyName("architecture")] string? Architecture,
    [property: JsonPropertyName("discovery")] string? Discovery,
    [property: JsonPropertyName("theme")] string? Theme,
    [property: JsonPropertyName("design")] string? Design,
    [property: JsonPropertyName("standards")] string? Standards,
    [property: JsonPropertyName("model")] string? Model,
    [property: JsonPropertyName("governance")] string? Governance,
    [property: JsonPropertyName("local_only"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? LocalOnly = null);
