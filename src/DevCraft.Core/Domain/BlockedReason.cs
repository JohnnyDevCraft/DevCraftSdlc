namespace DevCraft.Core.Domain;

/// <summary>Why a blocked Feature is not moving (WI-133 R5.7). Serialized by name for the Board, detail and CLI.</summary>
public enum BlockedReason
{
    /// <summary>A resolver starts only when the operator presses Run (level None, or a gated Blocked agent).</summary>
    WaitingForRun,

    /// <summary>A resolver will start when a slot or copy is free; Run was pressed or automation allows it.</summary>
    RunQueued,

    /// <summary>No Blocked agent applies to the Project.</summary>
    NoBlockedAgent,

    /// <summary>Automatic resolution stopped at MaxBlockResolutionAttempts.</summary>
    LimitReached,

    /// <summary>The working copy is quarantined, so nothing starts automatically.</summary>
    Quarantined,

    /// <summary>A resolver is running now.</summary>
    ResolverRunning,

    /// <summary>A resolver already tried this block (escalated, failed or timed out), or there is no copy: the operator acts.</summary>
    AwaitingOperator,
}
