namespace DevCraft.Core.Automation;

/// <summary>A reserved copy to put on the branch's commit, outside the loop's lock.</summary>
public sealed record ReviewFolderRequest(Guid FeatureId, Guid RepoId, string Path, string Branch, string Commit);
