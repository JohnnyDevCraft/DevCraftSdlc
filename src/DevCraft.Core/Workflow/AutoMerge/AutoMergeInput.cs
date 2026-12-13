using DevCraft.Core.Domain;

namespace DevCraft.Core.Workflow.AutoMerge;

/// <summary>Everything the decision depends on (WI-145 R7), collected by AutoMergeReader so the decision stays pure.</summary>
/// <param name="Evidence">Null when the pull request or the local repository was not read yet, or could not be read.</param>
/// <param name="Request">What became of the merge request for this head; null when none was made.</param>
/// <param name="RulesError">Why the base branch's rules could not be read at the last attempt; null when they were.</param>
public sealed record AutoMergeInput(
    bool ProjectSwitch,
    bool ServiceSwitch,
    FeatureStatus FeatureStatus,
    IReadOnlyList<ReviewerState> Reviewers,
    MergeEvidence? Evidence,
    MergeRequestOutcome? Request,
    string? RequestError,
    IReadOnlyList<AutoMergeReason> Holds,
    string? RulesError = null,
    int RulesFailures = 0);
