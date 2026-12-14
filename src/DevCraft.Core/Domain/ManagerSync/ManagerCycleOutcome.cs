namespace DevCraft.Core.Domain.ManagerSync;

/// <summary>How the last sync cycle ended for completeness, beside the connection status (WI-151 R21).</summary>
public enum ManagerCycleOutcome
{
    /// <summary>No cycle recorded yet.</summary>
    None,

    /// <summary>Everything eligible was sent and processed.</summary>
    Complete,

    /// <summary>The cycle ran but records stayed held or unprocessed.</summary>
    Partial,

    /// <summary>The cycle failed (transport or Manager error).</summary>
    Failed,
}
