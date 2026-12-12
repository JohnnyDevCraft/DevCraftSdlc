using DevCraft.Core.Automation;

namespace DevCraft.Core.Workflow.AutoMerge;

/// <summary>
/// What one read of a pull request lacks for a merge (WI-145 R14 to R18, R20, R21). Pure. Only the values listed as good
/// pass; anything missing or new is a reason to wait.
/// </summary>
public static class PullRequestConditions
{
    /// <param name="expectedBase">The configured base branch; null or empty means the repository's default branch.</param>
    public static IReadOnlyList<AutoMergeReason> Check(PullRequestSnapshot pr, string? branch, string? expectedBase)
    {
        switch (pr.State)
        {
            case "OPEN": break;
            // A merged one completes the Feature; only a merge that missed commits is left for the status.
            case "MERGED": return [PullRequestReasons.MergedWithoutLatest];
            case "CLOSED": return [PullRequestReasons.Closed];
            default: return [PullRequestReasons.StateUnknown(pr.State)];
        }

        var reasons = new List<AutoMergeReason>();
        Identity(reasons, pr, branch, string.IsNullOrWhiteSpace(expectedBase) ? pr.DefaultBranch : expectedBase);
        Reviews(reasons, pr);
        Containment(reasons, pr);
        var general = Checks(reasons, pr);

        // GitHub's summary values say nothing new when a precise reason is already there, but alone they still stop a merge.
        if (reasons.Count == 0 && pr.MergeState is not ("CLEAN" or "HAS_HOOKS"))
        {
            reasons.Add(pr.MergeState is "UNKNOWN" or null ? PullRequestReasons.MergeableUnknown : PullRequestReasons.MergeState(pr.MergeState));
        }

        if (reasons.Count == 0 && general is not null)
        {
            reasons.Add(general);
        }

        return reasons;
    }

    private static void Identity(List<AutoMergeReason> reasons, PullRequestSnapshot pr, string? branch, string? expectedBase)
    {
        if (pr.IsFork)
        {
            reasons.Add(PullRequestReasons.Fork);
        }

        if (pr.HeadRef != branch)
        {
            reasons.Add(PullRequestReasons.HeadMismatch(pr.HeadRef, branch));
        }

        if (pr.BaseRef != expectedBase)
        {
            reasons.Add(PullRequestReasons.BaseMismatch(pr.BaseRef, expectedBase ?? "unknown"));
        }

        if (pr.BranchTip != pr.HeadCommit)
        {
            reasons.Add(PullRequestReasons.HeadMoving);
        }

        if (pr.IsDraft)
        {
            reasons.Add(PullRequestReasons.Draft);
        }

        if (pr.GitHubAutoMerge)
        {
            reasons.Add(PullRequestReasons.GitHubAutoMerge);
        }

        if (pr.InMergeQueue)
        {
            reasons.Add(PullRequestReasons.GitHubQueue);
        }
    }

    private static void Reviews(List<AutoMergeReason> reasons, PullRequestSnapshot pr)
    {
        switch (pr.ReviewDecision)
        {
            case null or "APPROVED": break;
            case "CHANGES_REQUESTED": reasons.Add(PullRequestReasons.ChangesRequested); break;
            case "REVIEW_REQUIRED": reasons.Add(PullRequestReasons.ReviewRequired); break;
            default: reasons.Add(PullRequestReasons.ReviewUnknown(pr.ReviewDecision)); break;
        }
    }

    private static void Containment(List<AutoMergeReason> reasons, PullRequestSnapshot pr)
    {
        // The comparison decides, never the merge state BEHIND, which GitHub gives only with a matching branch rule (R20).
        if (pr.BehindBy is null || pr.BaseCommit is null)
        {
            reasons.Add(PullRequestReasons.ContainmentUnknown);
        }
        else if (pr.BehindBy != 0)
        {
            reasons.Add(PullRequestReasons.Behind);
        }

        if (pr.Mergeable == "CONFLICTING")
        {
            reasons.Add(PullRequestReasons.Conflicts);
        }
        else if (pr.Mergeable != "MERGEABLE")
        {
            reasons.Add(PullRequestReasons.MergeableUnknown);
        }
    }

    /// <summary>Adds what the single checks say and returns what only GitHub's roll-up says.</summary>
    private static AutoMergeReason? Checks(List<AutoMergeReason> reasons, PullRequestSnapshot pr)
    {
        if (pr.Checks.Count == 0)
        {
            reasons.Add(PullRequestReasons.ChecksNone);
            return null;
        }

        Add(CheckResult.Failed, PullRequestReasons.ChecksFailed);
        Add(CheckResult.Pending, PullRequestReasons.ChecksRunning);
        Add(CheckResult.Unknown, PullRequestReasons.ChecksUnknown);
        if (pr.Checks.All(c => c.Result == CheckResult.Acceptable))
        {
            reasons.Add(PullRequestReasons.ChecksNonePassed);
        }

        return pr.Rollup == "SUCCESS" ? null : PullRequestReasons.ChecksRollup(pr.Rollup);

        void Add(CheckResult result, Func<IEnumerable<string>, AutoMergeReason> reason)
        {
            var names = pr.Checks.Where(c => c.Result == result).Select(c => c.Name).Distinct().ToList();
            if (names.Count > 0)
            {
                reasons.Add(reason(names));
            }
        }
    }
}
