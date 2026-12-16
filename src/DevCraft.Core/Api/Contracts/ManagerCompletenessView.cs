namespace DevCraft.Core.Api.Contracts;

/// <summary><c>GET /api/manager/completeness</c>: counts per entity type in dependency order, then per Project by name (WI-151 TASK-103).</summary>
public sealed record ManagerCompletenessView(IReadOnlyList<ManagerCompletenessRowView> Types, IReadOnlyList<ManagerCompletenessRowView> Projects);
