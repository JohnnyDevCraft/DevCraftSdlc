namespace DevCraft.Core.ManagerSync;

/// <summary>
/// What a Full or Reconciliation session sends, and why it cannot be complete (WI-151 TASK-090, TASK-091):
/// <see cref="Omitted"/> live records changed after the scan and left for the next one; <see cref="Held"/> live, eligible
/// records held (acknowledged before or not), apart from the probes sent in <see cref="Records"/>.
/// </summary>
public sealed record ManagerOutboxSnapshot(IReadOnlyList<ManagerOutgoingRecord> Records, IReadOnlyList<ManagerSyncRef> Omitted, int Held)
{
    /// <summary>True when a session sending only <see cref="Records"/> must not complete as <c>Completed</c>.</summary>
    public bool Incomplete => Omitted.Count > 0 || Held > 0;
}
