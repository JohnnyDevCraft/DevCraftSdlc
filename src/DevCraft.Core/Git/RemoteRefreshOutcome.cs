namespace DevCraft.Core.Git;

/// <summary>
/// The result of refreshing one Project's remote (WI-151 R3, R7). <see cref="StoredValue"/> is what the Project should hold
/// afterwards; <see cref="Describe"/> is safe to show or log: every URL in it has its credentials masked.
/// </summary>
public sealed record RemoteRefreshOutcome(
    RemoteRefreshOutcomeKind Kind,
    string Previous,
    string StoredValue,
    IReadOnlyList<string> FoundRepositories,
    string? DuplicateOf)
{
    public Guid ProjectId { get; init; }

    public string ProjectName { get; init; } = "";

    /// <summary>The refresh changes the stored value.</summary>
    public bool Changes => !string.Equals(Previous, StoredValue, StringComparison.Ordinal);

    /// <summary>The outcome changes or withholds a value, or names a duplicate, so it is shown in reports and logs (R7).</summary>
    public bool Reportable => Kind is RemoteRefreshOutcomeKind.Fill or RemoteRefreshOutcomeKind.StripCredentials
        or RemoteRefreshOutcomeKind.Conflict or RemoteRefreshOutcomeKind.CopiesDisagree or RemoteRefreshOutcomeKind.UnsafeOrigin
        || DuplicateOf is not null;

    /// <summary>A conflict the operator resolves by editing the Project.</summary>
    public bool IsConflict => Kind is RemoteRefreshOutcomeKind.Conflict or RemoteRefreshOutcomeKind.CopiesDisagree or RemoteRefreshOutcomeKind.UnsafeOrigin;

    public string Describe()
    {
        var project = ProjectName.Length == 0 ? "The Project" : ProjectName;
        var found = string.Join(", ", FoundRepositories.Select(StoredRemoteUrl.Display));
        var text = Kind switch
        {
            RemoteRefreshOutcomeKind.Fill => $"{project}: remote filled with {StoredRemoteUrl.Display(StoredValue)}.",
            RemoteRefreshOutcomeKind.StripCredentials => $"{project}: credentials removed from the stored remote {StoredRemoteUrl.Display(StoredValue)}.",
            RemoteRefreshOutcomeKind.Conflict => $"{project}: its working copy reports {found}, a different repository from the stored remote {StoredRemoteUrl.Display(Previous)}. The stored value is kept; edit the Project if the repository moved.",
            RemoteRefreshOutcomeKind.CopiesDisagree => $"{project}: its working copies report different repositories ({found}). The stored remote {StoredRemoteUrl.Display(Previous)} is kept; edit the Project to choose.",
            RemoteRefreshOutcomeKind.UnsafeOrigin => $"{project}: a working copy reports an origin that is not a repository URL ({found}). It is not stored; the stored remote {StoredRemoteUrl.Display(Previous)} is kept. Check that copy's Git configuration.",
            RemoteRefreshOutcomeKind.NoChange => $"{project}: the stored remote matches its working copies.",
            _ => $"{project}: no origin could be read; the stored remote is kept.",
        };

        return DuplicateOf is null ? text : $"{text} The same repository is also the remote of {DuplicateOf}; nothing was merged or relinked.";
    }
}
