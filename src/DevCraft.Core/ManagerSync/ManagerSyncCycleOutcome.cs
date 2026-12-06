namespace DevCraft.Core.ManagerSync;

/// <summary>How a sync cycle ended, which decides the loop's next wait (TASK-104).</summary>
public enum ManagerSyncCycleOutcome
{
    /// <summary>The cycle ran; wait the interval.</summary>
    Succeeded,

    /// <summary>Manager or the network failed; back off and try again (R5, R13).</summary>
    Failed,

    /// <summary>Not connected, reconnect required, or Manager reports the installation disconnected or disabled; no timer until the operator acts (R13).</summary>
    Stopped,
}
