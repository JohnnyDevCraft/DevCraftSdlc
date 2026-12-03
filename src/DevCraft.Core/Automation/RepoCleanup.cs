using DevCraft.Core.Domain;

namespace DevCraft.Core.Automation;

/// <summary>The one place that writes a copy's cleanup state, so every writer sets the four fields the same way.</summary>
public static class RepoCleanup
{
    /// <summary>How long a Failed copy waits before the loop retries it on its own (D8). Retry and Reset ignore it.</summary>
    public static readonly TimeSpan RetryBackoff = TimeSpan.FromMinutes(10);

    public static void MarkPending(Repo repo, Guid? featureId, DateTime now)
    {
        repo.CleanupStatus = RepoCleanupStatus.Pending;
        repo.CleanupFeatureId = featureId;
        repo.CleanupError = null;
        repo.CleanupAt = now;
    }

    public static void MarkFailed(Repo repo, string error, DateTime now)
    {
        repo.CleanupStatus = RepoCleanupStatus.Failed;
        repo.CleanupError = error;
        repo.CleanupAt = now;
    }

    public static void Clear(Repo repo)
    {
        repo.CleanupStatus = RepoCleanupStatus.None;
        repo.CleanupError = null;
        repo.CleanupAt = null;
        repo.CleanupFeatureId = null;
    }

    /// <summary>True when a Failed copy may be retried automatically.</summary>
    public static bool BackoffElapsed(Repo repo, DateTime now) =>
        repo.CleanupStatus != RepoCleanupStatus.Failed || repo.CleanupAt is null || now - repo.CleanupAt.Value >= RetryBackoff;
}
