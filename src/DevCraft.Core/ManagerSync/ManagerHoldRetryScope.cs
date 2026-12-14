namespace DevCraft.Core.ManagerSync;

/// <summary>Which holds an operator retry clears (WI-151 TASK-054).</summary>
public enum ManagerHoldRetryScope
{
    /// <summary>One record.</summary>
    Record,

    /// <summary>A Project and every record under it.</summary>
    Project,

    /// <summary>Every held record.</summary>
    All,
}
