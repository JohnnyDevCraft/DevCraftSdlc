namespace DevCraft.Core.ManagerSync;

/// <summary>Fixed, operator-facing sync reasons (R24, R25, R13).</summary>
public static class ManagerSyncMessages
{
    /// <summary>A 409 epoch conflict against a Manager without <c>safe-full-sync</c> (R24, A4).</summary>
    public const string FullSyncNeeded = "A full sync is needed; this Manager does not support it yet (WI-129)";

    /// <summary>Reconcile against a Manager without <c>safe-full-sync</c> (R25).</summary>
    public const string ReconcileNeedsNewerManager = "Reconcile needs a newer Manager (WI-129)";

    public const string NotConnected = "Connect to DevCraft Manager first.";
}
