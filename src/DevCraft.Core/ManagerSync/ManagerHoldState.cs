using DevCraft.Core.Domain.ManagerSync;

namespace DevCraft.Core.ManagerSync;

/// <summary>Clears the typed hold columns of a sync row (WI-151 R9); the caller clears <c>HeldReason</c>.</summary>
internal static class ManagerHoldState
{
    /// <summary>No longer held; the attempt count stays, so an automatic retry that fails again still meets the cap.</summary>
    public static void Clear(ManagerSyncRecord row)
    {
        row.HoldKind = ManagerHoldKind.None;
        row.HeldParentType = null;
        row.HeldParentSourceId = null;
        row.NextAttemptAt = null;
    }

    /// <summary>A fresh start (a change, a capability change or the operator): the attempt count goes back to zero.</summary>
    public static void Reset(ManagerSyncRecord row)
    {
        Clear(row);
        row.HoldAttempts = 0;
    }
}
