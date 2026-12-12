using DevCraft.Core.Domain;

namespace DevCraft.Core.Api.Contracts;

public sealed record AgentRequest(
    string? Name,
    Guid SystemId,
    Guid ModelId,
    Guid? ThinkingLevelId,
    string? PersonaPrompt,
    Guid? ProjectId,
    FeatureStatus? Status,
    bool Gated,
    bool? Active,
    List<Guid>? SkillIds,
    List<Guid>? GovernanceIds,
    AgentRole? Role = null);
