namespace DevCraft.Core.Automation;

/// <summary>A copy reserved for the reviews of one Feature at one commit; <paramref name="Ready"/> once it stands there.</summary>
public sealed record ReviewFolder(Guid FeatureId, Guid RepoId, string Path, string Commit, bool Ready);
