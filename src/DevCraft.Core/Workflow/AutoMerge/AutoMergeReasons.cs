using DevCraft.Core.Domain;

namespace DevCraft.Core.Workflow.AutoMerge;

/// <summary>
/// Every reason and its text, in one place (WI-145 R43), so the Board, Feature details, the CLI, the Feature log and the
/// API say the same thing. Reasons about GitHub's answer are in PullRequestReasons.
/// </summary>
public static class AutoMergeReasons
{
    public const string ReadyCode = "ready";
    public const string MergedCode = "merged";

    public static AutoMergeReason Ready { get; } =
        new(AutoMergeStatus.Ready, ReadyCode, "Everything passed. DevCraft checks once more and then merges it.");

    public static AutoMergeReason Merged(bool byDevCraft) =>
        new(AutoMergeStatus.Merged, MergedCode, byDevCraft ? "Merged by DevCraft." : "Merged outside DevCraft's automatic merge.");

    public static AutoMergeReason NotInApproval { get; } =
        new(AutoMergeStatus.Held, "hold-not-in-approval", "The Feature is not in Approval.");

    // Reviews

    public static AutoMergeReason NoReviewers { get; } = new(AutoMergeStatus.HumanMergeRequired, "no-reviewers",
        "No active reviewer applies to this Project, so DevCraft never merges it automatically.", NeedsPerson: true);

    public static AutoMergeReason ReviewBlocking(IEnumerable<string> names) => new(AutoMergeStatus.ReviewBlocked, "review-blocking",
        $"Blocking findings from {Join(names)}. Return the Feature to Implementation, or press Run to review it again.", NeedsPerson: true);

    public static AutoMergeReason ReviewsIncomplete(IEnumerable<string> names) => new(AutoMergeStatus.WaitingForReviewers, "reviews-incomplete",
        $"No approval from {Join(names)}: the review ended without a verdict for this commit. Press Run to review it again.", NeedsPerson: true);

    public static AutoMergeReason ReviewsOpen(IEnumerable<string> names) => new(AutoMergeStatus.WaitingForReviewers, "reviews-open",
        $"Waiting for the review of {Join(names)}.");

    // The merge request

    public static AutoMergeReason Merging { get; } =
        new(AutoMergeStatus.Merging, "merging", "DevCraft asked for the merge and is waiting for the result.");

    public static AutoMergeReason Queued { get; } =
        new(AutoMergeStatus.Queued, "queued", "The pull request is in GitHub's merge queue. DevCraft sends nothing more for it.");

    public static AutoMergeReason Refused(string? error) => new(AutoMergeStatus.HumanMergeRequired, "merge-refused",
        $"The merge was refused: {Sentence(error ?? "no reason was given")} DevCraft does not try this commit again until something changes or you press Run.", NeedsPerson: true);

    public static AutoMergeReason RequestUnknown { get; } = new(AutoMergeStatus.HumanMergeRequired, "merge-outcome-unknown",
        "The outcome of DevCraft's merge request is unknown. Check the pull request, then press Run to let DevCraft try again.", NeedsPerson: true);

    // Build & Test of a local-only repository

    public static AutoMergeReason ValidationWaits { get; } = new(AutoMergeStatus.Validating, "validation-waiting",
        "Build & Test starts once every reviewer approved this commit and an agent slot is free.");

    public static AutoMergeReason ValidationRunning { get; } =
        new(AutoMergeStatus.Validating, "validation-running", "Build & Test is running for this commit.");

    public static AutoMergeReason ValidationFailed(string? why) => new(AutoMergeStatus.ValidationFailed, "validation-failed",
        $"Build & Test failed: {Sentence(why ?? "the result is unknown")} Return the Feature to Implementation, or press Run to try it again.", NeedsPerson: true);

    public static AutoMergeReason NoBuildTestAgent { get; } = new(AutoMergeStatus.HumanMergeRequired, "validation-no-agent",
        "No Build & Test agent: add one in Agents, or set the built-in agent in Settings.", NeedsPerson: true);

    public static AutoMergeReason LocalConflict(string baseBranch, IEnumerable<string> paths) => new(AutoMergeStatus.ValidationFailed, "validation-conflict",
        $"The branch conflicts with {baseBranch} in: {Join(paths)}. Return the Feature to Implementation to resolve it.", NeedsPerson: true);

    public static AutoMergeReason LocalMergeUnknown(string why) => new(AutoMergeStatus.ValidationFailed, "validation-unreadable", Sentence(why), NeedsPerson: true);

    public static AutoMergeReason AlreadyOnBase(string baseBranch) => new(AutoMergeStatus.HumanMergeRequired, "already-on-base",
        $"The reviewed commit is already on {baseBranch}, and DevCraft did not put it there. Confirm the completion of the Feature.", NeedsPerson: true);

    // Evidence that is not there

    public static AutoMergeReason NotReadYet { get; } =
        new(AutoMergeStatus.WaitingForChecks, "not-read", "DevCraft has not read the state of this change yet.");

    // Holds (R41)

    public static AutoMergeReason LockedGroup(string group) =>
        new(AutoMergeStatus.Held, "hold-locked-group", $"The Repo Group {group} is locked.", NeedsPerson: true);

    public static AutoMergeReason Quarantined(string? why) => new(AutoMergeStatus.Held, "hold-quarantined",
        $"The working copy is quarantined{(string.IsNullOrWhiteSpace(why) ? "." : ": " + Sentence(why))}", NeedsPerson: true);

    public static AutoMergeReason MissingCopy { get; } =
        new(AutoMergeStatus.Held, "hold-missing-copy", "The Feature has no working copy on this computer.", NeedsPerson: true);

    public static AutoMergeReason OpenRun { get; } =
        new(AutoMergeStatus.Held, "hold-open-run", "An agent run of this Feature is still open.");

    public static AutoMergeReason SharedCopy(string feature) =>
        new(AutoMergeStatus.Held, "hold-shared-copy", $"The Feature {feature} uses the same working copy.", NeedsPerson: true);

    public static AutoMergeReason Stopping { get; } =
        new(AutoMergeStatus.Held, "hold-stopping", "The DevCraft service is stopping.");

    // Switches

    /// <summary>Null when both switches are on.</summary>
    public static AutoMergeReason? SwitchOff(bool project, bool service) => (project, service) switch
    {
        (true, true) => null,
        (false, true) => Off("switch-project-off"),
        (true, false) => Off("switch-service-off"),
        _ => Off("switch-both-off"),
        // The text is the same as the effective state, plus what to do.
    } is { } reason ? reason with { Text = $"{SwitchText(project, service)} A person must merge it." } : null;

    public static string SwitchText(bool project, bool service) => (project, service) switch
    {
        (true, true) => "Automatic merge is on.",
        (false, true) => "Automatic merge is off for this Project.",
        (true, false) => "Automatic merge is off: the master switch in Settings is off.",
        _ => "Automatic merge is off: the master switch in Settings and the switch of this Project are off.",
    };

    private static AutoMergeReason Off(string code) => new(AutoMergeStatus.HumanMergeRequired, code, "", NeedsPerson: true);

    internal static string Join(IEnumerable<string> names) => string.Join(", ", names);

    /// <summary>The text on one line, ending with a full stop.</summary>
    internal static string Sentence(string text)
    {
        var line = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return line.EndsWith('.') ? line : line + ".";
    }
}
