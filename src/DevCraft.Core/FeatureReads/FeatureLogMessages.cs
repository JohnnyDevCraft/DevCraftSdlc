namespace DevCraft.Core.FeatureReads;

/// <summary>
/// The fixed log texts DevCraft writes and the handoff recognizes (WI-8 TASK-106, D7). The writers build their entries
/// from these, so the text stays character-for-character what earlier versions logged.
/// </summary>
public static class FeatureLogMessages
{
    /// <summary>Starts the entry an Implementation run writes when it reports completion.</summary>
    public const string ImplementationFinishedPrefix = "Implementation finished. Pull request title: ";

    /// <summary>Starts the entry written when the pull request moves the Feature to Approval.</summary>
    public const string PullRequestPrefix = "Pull request: ";

    /// <summary>Starts the entry written when the operator moves a Feature out of Implementation by hand.</summary>
    public const string ManualMovePrefix = "Moved from Implementation to ";

    /// <summary>Ends the entry written when a run starts, after the run kind.</summary>
    public const string RunStartedSuffix = " run started.";

    /// <summary>Starts the notice written when a run reports after its Feature moved on.</summary>
    public const string LateReportPrefix = "A late report from the ";

    /// <summary>The entry written when the operator cancels a Feature.</summary>
    public const string CanceledMessage = "Canceled by the operator.";

    public static string ImplementationFinished(string prTitle) => ImplementationFinishedPrefix + prTitle;

    public static string PullRequest(string url) => PullRequestPrefix + url;

    public static string ManualMove(object target, string by) => $"{ManualMovePrefix}{target} by {by}.";

    public static string RunStarted(object kind) => $"{kind}{RunStartedSuffix}";

    public static string LateReport(object runStatus, object featureStatus) =>
        $"{LateReportPrefix}{runStatus} run was ignored; the Feature is now {featureStatus}.";
}
