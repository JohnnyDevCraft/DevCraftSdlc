namespace DevCraft.Core.Api.Contracts;

/// <summary>The skills and governance linked to an agent.</summary>
public sealed record AgentLinks(List<Guid>? SkillIds, List<Guid>? GovernanceIds);
