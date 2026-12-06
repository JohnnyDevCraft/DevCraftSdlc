namespace DevCraft.Core.ManagerSync;

/// <summary>Everything a Full or Reconciliation session sends, and whether a held record is one Manager already has.</summary>
public sealed record ManagerOutboxSnapshot(IReadOnlyList<ManagerOutgoingRecord> Records, bool KnownRecordHeld);
