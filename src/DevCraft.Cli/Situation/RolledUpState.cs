namespace DevCraft.Cli.Situation;

/// <summary>
/// The summarized or rolled-up state of a log entry or summary (R7.13, AN-03): Yes when it is linked to a summary,
/// Legacy (v1) when Version 1 summarized it with the parent unknown, otherwise blank.
/// </summary>
public static class RolledUpState
{
    public const string Yes = "Yes";
    public const string Legacy = "Legacy (v1)";

    public static string Of(Guid? summaryId, bool legacySummarized) =>
        summaryId is not null ? Yes : legacySummarized ? Legacy : "";
}
