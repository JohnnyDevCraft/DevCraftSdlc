namespace DevCraft.Core.Api.Contracts;

/// <summary>A log entry's resolution after a resolve or reopen call (WI-132 R3.8).</summary>
public sealed record LogResolutionState(Guid Id, bool Resolved, DateTime? ResolvedAt, string? ResolvedBy, Guid? ResolvedByRunId, string? ResolutionNote);

/// <summary>Body of <c>POST /api/features/{id}/logs/{logId}/resolve</c>: a required note, and the run when an agent resolves.</summary>
public sealed record ResolveLogRequest(string? Note, Guid? RunId = null);

/// <summary>Body of <c>POST /api/features/{id}/logs/{logId}/reopen</c>.</summary>
public sealed record ReopenLogRequest(Guid? RunId = null);
