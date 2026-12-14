namespace DevCraft.Core.Git;

/// <summary>
/// One remote refresh outcome a Repo Group scan shows (WI-151 R7). Every URL here has its credentials masked.
/// </summary>
public sealed record RepoScanRemoteEntry(string Project, string Kind, string OldValue, string NewValue, string Note)
{
    public static RepoScanRemoteEntry From(RemoteRefreshOutcome outcome) => new(
        outcome.ProjectName,
        outcome.Kind.ToString(),
        StoredRemoteUrl.Display(outcome.Previous),
        StoredRemoteUrl.Display(outcome.StoredValue),
        outcome.Describe());
}
