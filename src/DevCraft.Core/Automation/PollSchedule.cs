using DevCraft.Core.Workflow.AutoMerge;

namespace DevCraft.Core.Automation;

/// <summary>When a pull request is read again (WI-145 R13).</summary>
public static class PollSchedule
{
    private static readonly TimeSpan Normal = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan Quick = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan WaitingForPerson = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan Longest = TimeSpan.FromMinutes(15);

    /// <summary>GitHub computes "mergeable" in the background; this many quick reads give it the time.</summary>
    public const int QuickReads = 5;

    /// <param name="unknownReads">Reads in a row, this one included, where GitHub did not know yet whether it can merge.</param>
    public static TimeSpan AfterRead(bool mergeableUnknown, int unknownReads, IReadOnlyList<AutoMergeReason> reasons) =>
        mergeableUnknown && unknownReads <= QuickReads ? Quick
        : reasons.Count > 0 && reasons.All(r => r.NeedsPerson) ? WaitingForPerson
        : Normal;

    /// <param name="failures">Failed reads in a row, this one included.</param>
    public static TimeSpan AfterFailure(PullRequestRead read, int failures, DateTime now) => read.Failure switch
    {
        PullRequestReadFailure.NotSignedIn => Longest,
        PullRequestReadFailure.RateLimited => read.RetryAt is { } at && at > now ? at - now : Longest,
        _ => TimeSpan.FromSeconds(Math.Min(Longest.TotalSeconds, Normal.TotalSeconds * Math.Pow(2, Math.Min(failures - 1, 10)))),
    };
}
