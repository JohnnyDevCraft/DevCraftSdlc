namespace DevCraft.Core.Domain.ManagerSync;

/// <summary>Why a sync record is held, as data rather than reason text (WI-151 R9).</summary>
public enum ManagerHoldKind
{
    /// <summary>Not held.</summary>
    None,

    /// <summary>The local validator holds it (or its parent); recomputed on every scan.</summary>
    Validator,

    /// <summary>Manager named a missing parent (<c>missing_parent</c>); retried after the parent is acknowledged.</summary>
    Dependency,

    /// <summary>Manager rejected the data (<c>invalid_record</c>, or a 422 without a reason code); waits for a change.</summary>
    Rejected,

    /// <summary>Manager refused the record as too large (HTTP 413); waits for a change.</summary>
    TooLarge,

    /// <summary>Manager failed on the record repeatedly (5xx); probed after a window.</summary>
    ServerError,

    /// <summary>Manager lacks a capability the record needs (for example <c>local-only-projects</c>).</summary>
    NeedsManagerUpgrade,
}
