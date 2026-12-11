namespace DevCraft.Core.Git;

/// <summary>
/// The remotes <c>git remote</c> lists (WI-143 R6.1, D7). Three states: remotes found, none found (local-only), or Git
/// could not read the repository (an error, never treated as local-only, R6.3).
/// </summary>
public sealed record RemotesResult(bool Ok, IReadOnlyList<string> Names, string? Error)
{
    /// <summary>The repository was read and has no remote at all.</summary>
    public bool LocalOnly => Ok && Names.Count == 0;

    public static RemotesResult Failed(string error) => new(false, [], error);
}
