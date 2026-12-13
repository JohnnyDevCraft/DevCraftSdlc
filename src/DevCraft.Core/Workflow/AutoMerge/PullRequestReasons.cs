using DevCraft.Core.Domain;

namespace DevCraft.Core.Workflow.AutoMerge;

/// <summary>The reasons that come from the pull request (WI-145 R14 to R22), with the one text each has everywhere.</summary>
public static class PullRequestReasons
{
    public static AutoMergeReason NoPullRequest { get; } = Person("no-pull-request",
        "The repository has a remote but this Feature has no pull request, so a person must merge it.");

    public static AutoMergeReason NotGitHub { get; } = Person("not-github",
        "The pull request is not on GitHub, so DevCraft cannot read or merge it. A person must merge it.");

    public static AutoMergeReason ReadFailed(string error, bool needsPerson) => new(AutoMergeStatus.WaitingForChecks, "read-failed",
        $"DevCraft could not read the pull request: {AutoMergeReasons.Sentence(error)}", needsPerson);

    /// <summary>Failed reads of the rules in a row after which a person is asked to look (Code Review finding 4).</summary>
    public const int RulesFailuresForAPerson = 3;

    public const string RulesUnreadableCode = "rules-unreadable";

    public static AutoMergeReason RulesUnreadable(string error, int failures) => failures >= RulesFailuresForAPerson
        ? Person(RulesUnreadableCode, $"DevCraft does not merge while {error}. It keeps trying, less often; check that gh may read the rules of this repository.")
        : Waiting(RulesUnreadableCode, $"DevCraft does not merge while {error}. It tries again shortly.");

    public static AutoMergeReason ReviewFolder(string error) => new(AutoMergeStatus.WaitingForReviewers, "review-folder",
        $"No working copy could be put on the commit to review: {AutoMergeReasons.Sentence(error)}", NeedsPerson: true);

    // The pull request itself

    public static AutoMergeReason MergedWithoutLatest { get; } = Person("merged-without-latest",
        "The pull request was merged without the latest commits of its branch. Check the branch, then complete the Feature or return it.");

    public static AutoMergeReason Closed { get; } = Person("closed",
        "The pull request was closed without a merge. Open it again, or return or cancel the Feature.");

    public static AutoMergeReason StateUnknown(string state) => Waiting("state-unknown", $"GitHub reports the pull request state {state}, which DevCraft does not know.");

    public static AutoMergeReason Draft { get; } = Person("draft", "The pull request is a draft. Mark it as ready for review.");

    public static AutoMergeReason Fork { get; } = Person("fork", "The pull request comes from a fork. A person must merge it.");

    public static AutoMergeReason Conflicts { get; } = Person("conflicts", "The pull request has merge conflicts. A human must resolve them on the branch.");

    public static AutoMergeReason ChangesRequested { get; } = Person("changes-requested", "A reviewer on GitHub requested changes.");

    public static AutoMergeReason ReviewRequired { get; } = Person("review-required", "GitHub requires a review by a person before this merge.");

    public static AutoMergeReason ReviewUnknown(string decision) => Waiting("review-unknown", $"GitHub reports the review decision {decision}, which DevCraft does not know.");

    public static AutoMergeReason BaseMismatch(string actual, string expected) => Person("base-mismatch",
        $"The pull request merges into {actual}, but this Project's base branch is {expected}.");

    public static AutoMergeReason HeadMismatch(string actual, string? expected) => Person("head-mismatch",
        $"The pull request's branch is {actual}, but the Feature's branch is {expected ?? "not set"}.");

    public static AutoMergeReason HeadMoving { get; } = Waiting("head-moving", "The branch has newer commits than the pull request shows. DevCraft reads it again.");

    public static AutoMergeReason Behind { get; } = new(AutoMergeStatus.WaitingForBranchUpdate, "branch-behind",
        "Not merged: the base moved; a human must update the branch.", NeedsPerson: true);

    public static AutoMergeReason ContainmentUnknown { get; } = Waiting("containment-unknown",
        "GitHub did not say whether the branch contains the latest commit of the base.");

    public static AutoMergeReason MergeableUnknown { get; } = Waiting("mergeable-unknown", "GitHub is still working out whether the pull request can be merged.");

    public static AutoMergeReason MergeState(string? state) => Person("merge-state",
        $"GitHub does not allow the merge (merge state {state ?? "missing"}). Check the pull request's requirements.");

    public static AutoMergeReason GitHubAutoMerge { get; } = Person("github-auto-merge",
        "GitHub's own auto-merge is turned on for this pull request. DevCraft did not turn it on and does not merge it; a person should check it.");

    public static AutoMergeReason GitHubQueue { get; } = new(AutoMergeStatus.Queued, "github-queue",
        "The pull request is already in GitHub's merge queue.");

    // Checks

    public static AutoMergeReason ChecksFailed(IEnumerable<string> names) => new(AutoMergeStatus.ChecksFailed, "checks-failed",
        $"Failed checks: {AutoMergeReasons.Join(names)}.", NeedsPerson: true);

    public static AutoMergeReason ChecksRunning(IEnumerable<string> names) => Waiting("checks-running", $"Waiting for checks: {AutoMergeReasons.Join(names)}.");

    public static AutoMergeReason ChecksUnknown(IEnumerable<string> names) => Waiting("checks-unknown", $"DevCraft does not know the result of these checks: {AutoMergeReasons.Join(names)}.");

    public static AutoMergeReason ChecksNone { get; } = Person("checks-none",
        "The pull request has no checks. DevCraft merges only when at least one check passed.");

    public static AutoMergeReason ChecksNonePassed { get; } = Person("checks-none-passed",
        "No check passed: all were skipped or neutral. DevCraft merges only when at least one check passed.");

    public static AutoMergeReason ChecksRollup(string? state) => Waiting("checks-rollup", $"GitHub's overall check state is {state ?? "missing"}, not SUCCESS.");

    public static AutoMergeReason Settling { get; } = Waiting("checks-settling",
        "Everything passed. DevCraft waits a minute after a new commit and reads the same checks twice before it merges.");

    private static AutoMergeReason Waiting(string code, string text) => new(AutoMergeStatus.WaitingForChecks, code, text);

    private static AutoMergeReason Person(string code, string text) => new(AutoMergeStatus.HumanMergeRequired, code, text, NeedsPerson: true);
}
