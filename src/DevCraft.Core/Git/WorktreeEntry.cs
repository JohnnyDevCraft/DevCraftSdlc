namespace DevCraft.Core.Git;

/// <summary>One entry of <c>git worktree list --porcelain</c>: its folder and checked-out branch (null when detached).</summary>
public sealed record WorktreeEntry(string Path, string? Branch);
