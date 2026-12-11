namespace DevCraft.Core.Api.Contracts;

/// <summary>
/// Body of <c>POST /api/launch</c> (WI-143 TASK-021): <c>vscode</c> or <c>terminal</c>, and the Feature (optionally one
/// of its Work Item's held copies) or a Repo. The folder is never taken from the request.
/// </summary>
public sealed record LaunchRequest(string? Target, Guid? FeatureId = null, Guid? RepoId = null);
