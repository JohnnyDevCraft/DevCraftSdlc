namespace DevCraft.Core.Git;

/// <summary>What reading a working copy's <c>origin</c> found (WI-151 R2).</summary>
public enum OriginResultKind
{
    /// <summary>Git reported an origin URL.</summary>
    Found,

    /// <summary>The repository was read and has no remote named <c>origin</c>.</summary>
    NoOrigin,

    /// <summary>The copy is missing, is not a repository, or Git could not read it in time.</summary>
    Unavailable,
}
