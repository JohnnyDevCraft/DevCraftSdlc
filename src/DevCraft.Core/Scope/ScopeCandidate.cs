namespace DevCraft.Core.Scope;

/// <summary>A tracked checkout that matches the launch directory, and the Project it belongs to.</summary>
public sealed record ScopeCandidate(Guid ProjectId, string ProjectName, Guid RepoId, string CheckoutPath);
