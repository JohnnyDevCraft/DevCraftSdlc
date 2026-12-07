using System.Text.Json.Serialization;

namespace DevCraft.Core.ManagerSync.Dtos;

/// <summary>
/// What Manager receives for a Work Item (Research T7, R18). <c>Dossier</c> and <c>InitPlan</c> are not sent. Manager
/// names the reproduction steps <c>repo_steps</c>.
/// </summary>
public sealed record WorkItemDto(
    [property: JsonPropertyName("number")] int Number,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("description")] string? Description,
    [property: JsonPropertyName("repo_steps")] string? RepoSteps,
    [property: JsonPropertyName("acceptance_criteria")] string? AcceptanceCriteria,
    [property: JsonPropertyName("system")] string System,
    [property: JsonPropertyName("external_id")] string? ExternalId,
    [property: JsonPropertyName("external_url")] string? ExternalUrl,
    [property: JsonPropertyName("date_created")] string DateCreated,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("date_completed")] string? DateCompleted,
    [property: JsonPropertyName("automation_level")] string AutomationLevel,
    [property: JsonPropertyName("last_error")] string? LastError,
    [property: JsonPropertyName("last_error_at")] string? LastErrorAt,
    [property: JsonPropertyName("last_error_dismissed_at")] string? LastErrorDismissedAt);
