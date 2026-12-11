namespace DevCraft.Core.Git;

/// <summary>
/// What <c>git merge-tree --write-tree</c> says a merge would do, without touching the working tree or index (WI-143
/// D5): clean, conflicting with the paths named, or not computable (old Git, missing refs).
/// </summary>
public sealed record MergePreviewResult(bool Clean, IReadOnlyList<string> ConflictPaths, string? Error);
