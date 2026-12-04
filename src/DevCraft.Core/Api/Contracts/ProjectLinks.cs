namespace DevCraft.Core.Api.Contracts;

public sealed record ProjectLinks(List<Guid>? StandardIds, List<Guid>? ArchitectureIds, List<Guid>? GovernanceIds);
