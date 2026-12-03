namespace DevCraft.Core.Automation;

/// <summary>How a verified reset to the base branch ended (Spec A, Req 1).</summary>
public enum GitSyncOutcome
{
    /// <summary>On the base branch, clean, and equal to its upstream (or local-only with no remote).</summary>
    Ok,

    /// <summary>The working copy folder or repository does not exist.</summary>
    Missing,

    /// <summary>The tree has uncommitted or untracked changes; nothing was touched.</summary>
    Dirty,

    /// <summary><c>git checkout</c> of the base branch failed.</summary>
    CheckoutFailed,

    /// <summary>The repository has a remote, but the base branch tracks no upstream.</summary>
    NoUpstream,

    /// <summary>The local base branch has commits its upstream does not have.</summary>
    Diverged,

    /// <summary>The fast-forward pull failed (network, credentials, timeout).</summary>
    PullFailed,
}
