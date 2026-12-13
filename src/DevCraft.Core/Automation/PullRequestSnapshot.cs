using System.Text.Json;

namespace DevCraft.Core.Automation;

/// <summary>
/// One complete read of a pull request (WI-145 R13). GitHub's own words stay as text, so a value DevCraft does not know is
/// still visible and is never taken for a good one.
/// </summary>
public sealed record PullRequestSnapshot(
    string Id,
    string State,
    bool IsDraft,
    bool IsFork,
    string? Mergeable,
    string? MergeState,
    string? ReviewDecision,
    string BaseRef,
    string? BaseCommit,
    string? DefaultBranch,
    string HeadRef,
    string HeadCommit,
    string? BranchTip,
    int? BehindBy,
    string? Rollup,
    string? MergeCommit,
    bool InMergeQueue,
    bool GitHubAutoMerge,
    bool MergeAllowed,
    bool SquashAllowed,
    bool RebaseAllowed,
    IReadOnlyList<PullRequestCheck> Checks,
    bool MergeQueueEnabled = false,
    bool LinearHistory = false)
{
    /// <summary>The checks by name, to see that two reads saw the same set (R19).</summary>
    public string CheckNames() => JsonSerializer.Serialize(Checks.Select(c => c.Name).Order(StringComparer.Ordinal));

    public string ToJson() => JsonSerializer.Serialize(this);

    public static PullRequestSnapshot FromJson(string json) => JsonSerializer.Deserialize<PullRequestSnapshot>(json)!;
}
