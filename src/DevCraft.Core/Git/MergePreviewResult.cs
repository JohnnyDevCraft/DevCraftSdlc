namespace DevCraft.Core.Git;

/// <summary>
/// What <c>git merge-tree --write-tree</c> says a merge would do, without touching the working tree or index (WI-143
/// D5): clean, conflicting with the paths named, or not computable (old Git, missing refs).
/// </summary>
/// <param name="Tree">The tree a clean merge would have (WI-145 R36).</param>
public sealed record MergePreviewResult(bool Clean, IReadOnlyList<string> ConflictPaths, string? Error, string? Tree = null);
