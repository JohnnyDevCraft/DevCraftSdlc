namespace DevCraft.Core.Domain.ManagerSync;

/// <summary>How far a remote directive has got on this machine (Research T8, A7, A8). Stored as text.</summary>
public enum ManagerDirectiveState
{
    /// <summary>Recorded locally; not yet acknowledged on Manager. Re-acknowledged after a restart.</summary>
    Received,

    /// <summary>Manager confirmed the acknowledgement. Re-checked and run after a restart.</summary>
    Acknowledged,

    /// <summary>The InProgress event was sent and the operation is running. Re-checked and run after a restart.</summary>
    Started,

    /// <summary>The effect and the outcome committed together; only the final event may still be outstanding.</summary>
    Applied,

    /// <summary>The final event was delivered. Nothing is left to do.</summary>
    Reported,

    /// <summary>The origin changed before the entry was reported; kept for local audit and never sent (A8).</summary>
    Abandoned,
}
