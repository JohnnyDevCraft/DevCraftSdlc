namespace DevCraft.Core.Git;

/// <summary>The result of Merge Locally or Recheck: the kind, a sentence for the operator, the target and any conflicting paths.</summary>
public sealed record LocalMergeOutcome(LocalMergeOutcomeKind Kind, string Message, LocalMergeTarget? Target = null, IReadOnlyList<string>? ConflictPaths = null)
{
    public IReadOnlyList<string> Conflicts => ConflictPaths ?? [];

    public static LocalMergeOutcome Refused(string message, LocalMergeTarget? target = null) => new(LocalMergeOutcomeKind.Refused, message, target);
}
