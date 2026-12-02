namespace DevCraft.Core.Domain;

/// <summary>
/// Whether a working copy is waiting to be, or failed to be, returned to its base branch (Spec B, Req 6-8). Any value
/// other than <see cref="None"/> keeps the copy away from new work until a verified reset succeeds.
/// </summary>
public enum RepoCleanupStatus
{
    None,
    Pending,
    Failed,
}
