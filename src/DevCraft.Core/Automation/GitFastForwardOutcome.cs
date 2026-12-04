namespace DevCraft.Core.Automation;

/// <summary>How a fast-forward of a copy's current branch from its upstream ended (Beta 12 R4.6).</summary>
public enum GitFastForwardOutcome
{
    /// <summary>The branch moved forward to its upstream.</summary>
    Updated,

    /// <summary>The branch already had everything its upstream has; nothing changed.</summary>
    UpToDate,

    /// <summary>The working copy folder or repository does not exist.</summary>
    Missing,

    /// <summary>The tree has uncommitted or untracked changes; nothing was fetched or touched.</summary>
    Dirty,

    /// <summary>HEAD is not on a branch.</summary>
    Detached,

    /// <summary>The current branch tracks no upstream.</summary>
    NoUpstream,

    /// <summary>The branch and its upstream both have commits the other lacks; a fast-forward is impossible.</summary>
    Diverged,

    /// <summary>The fetch of the upstream failed (network, credentials, timeout).</summary>
    FetchFailed,

    /// <summary>The fast-forward pull failed (network, credentials, timeout).</summary>
    PullFailed,

    /// <summary>The Git state could not be read.</summary>
    Failed,
}
