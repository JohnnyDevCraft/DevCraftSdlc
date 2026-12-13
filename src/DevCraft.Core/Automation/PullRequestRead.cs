namespace DevCraft.Core.Automation;

/// <summary>One read of a pull request: its state, or why there is none and, for a rate limit, when it resets.</summary>
public sealed record PullRequestRead(PullRequestSnapshot? Snapshot, PullRequestReadFailure? Failure = null, string? Error = null, DateTime? RetryAt = null)
{
    public static PullRequestRead Failed(PullRequestReadFailure failure, string error, DateTime? retryAt = null) => new(null, failure, error, retryAt);
}
