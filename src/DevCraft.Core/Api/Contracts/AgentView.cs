using DevCraft.Core.Domain;

namespace DevCraft.Core.Api.Contracts;

/// <summary>An agent as <c>GET /api/agents</c> and <c>GET /api/review-agents</c> describe it.</summary>
public sealed record AgentView(
    Guid Id,
    string Name,
    Guid SystemId,
    string? System,
    Guid ModelId,
    string? Model,
    Guid? ThinkingLevelId,
    string? ThinkingLevel,
    string? PersonaPrompt,
    Guid? ProjectId,
    string? Project,
    FeatureStatus? Status,
    bool? Gated,
    bool? Active,
    AgentRole? Role = null);
