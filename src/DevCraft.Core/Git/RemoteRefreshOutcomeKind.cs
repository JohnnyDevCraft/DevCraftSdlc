namespace DevCraft.Core.Git;

/// <summary>What a remote refresh decided for one Project (WI-151 R3).</summary>
public enum RemoteRefreshOutcomeKind
{
    /// <summary>The stored value was blank and one repository was found: it is filled.</summary>
    Fill,

    /// <summary>Same repository; the stored value only loses its credentials.</summary>
    StripCredentials,

    /// <summary>Same repository; nothing changes.</summary>
    NoChange,

    /// <summary>The copies report a different repository (including a rename or transfer): stored value kept, reported.</summary>
    Conflict,

    /// <summary>The working copies report different repositories: stored value kept, reported.</summary>
    CopiesDisagree,

    /// <summary>No origin, or no copy could be read: stored value kept.</summary>
    Keep,

    /// <summary>
    /// A working copy reports an origin that is neither a URL nor the scp form (for example one that starts with "-", or
    /// <c>ext::</c>): it is never stored, the stored value is kept and the outcome is reported (security review L1).
    /// </summary>
    UnsafeOrigin,
}
