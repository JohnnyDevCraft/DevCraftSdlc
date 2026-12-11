namespace DevCraft.Core.Domain;

/// <summary>
/// How a local-only Feature's branch reached its base branch (WI-143 R10.5, R10.7). Stored as text so new values can be
/// added without a schema change.
/// </summary>
public enum LocalMergeStatus
{
    None,
    Merged,
    MergedManually,
    Failed,
}
