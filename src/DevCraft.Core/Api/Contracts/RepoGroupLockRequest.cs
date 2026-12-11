namespace DevCraft.Core.Api.Contracts;

/// <summary>Body of <c>POST /api/repo-groups/{id}/lock</c>: the operator's optional reason for the hold (WI-143 R4.3).</summary>
public sealed record RepoGroupLockRequest(string? Note = null);
