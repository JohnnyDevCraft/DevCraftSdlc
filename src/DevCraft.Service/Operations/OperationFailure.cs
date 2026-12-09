namespace DevCraft.Service.Operations;

/// <summary>Why an operation stopped before its workflow rules ran.</summary>
public enum OperationFailure
{
    /// <summary>The workflow rules ran; see the result.</summary>
    None,

    /// <summary>The target does not exist.</summary>
    NotFound,

    /// <summary>The request itself is incomplete, for example an empty comment.</summary>
    Invalid,

    /// <summary>The caller may not do this, for example a run resolving an entry outside its rules (WI-132 R3.10).</summary>
    Forbidden,
}
