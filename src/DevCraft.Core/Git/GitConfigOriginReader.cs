namespace DevCraft.Core.Git;

/// <summary>
/// Tells a git working copy from a plain folder without running git. Origins are read through Git itself
/// (<see cref="ILocalGit.Origin"/>, WI-151 R2), which honours worktrees, included config and <c>insteadOf</c>.
/// </summary>
public static class GitConfigOriginReader
{
    /// <summary>True when the folder is a git working copy: it has a <c>.git</c> folder or file.</summary>
    public static bool IsWorkingCopy(string folder) =>
        Directory.Exists(Path.Combine(folder, ".git")) || File.Exists(Path.Combine(folder, ".git"));
}
