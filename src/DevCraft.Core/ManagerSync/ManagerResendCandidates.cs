namespace DevCraft.Core.ManagerSync;

/// <summary>
/// Acknowledged records Manager lacks or holds as deleted, from its inventory (WI-151 TASK-056). <see cref="Available"/>
/// is false, with a <see cref="Reason"/>, when Manager does not offer the inventory or it could not be read; the list is
/// then empty, never partial.
/// </summary>
public sealed record ManagerResendCandidates(bool Available, string? Reason, IReadOnlyList<ManagerSyncRef> Candidates)
{
    public static ManagerResendCandidates Unavailable(string reason) => new(false, reason, []);
}
