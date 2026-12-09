using DevCraft.Core.Domain;

namespace DevCraft.Core.Workflow;

/// <summary>
/// Which runs may resolve or reopen which log entries (WI-132 R3.10, A7): an Implementation step run, a review run and a
/// blocked run may handle any entry of their Feature; a resumed step run only the block that paused its step and the
/// answers after it (Comments written while Blocked or in the step); any other step run none. Calls without a run are the operator's (A8).
/// </summary>
public static class LogResolutionRules
{
    public const string ManagerRefusal = "DevCraft Manager cannot resolve or reopen log entries; the operator or the working agent records resolutions here.";

    public sealed record Entry(long Sequence, LogType Type, FeatureStatus Status);

    /// <summary>Why <paramref name="run"/> may not handle <paramref name="entry"/>, or null when it may.</summary>
    /// <param name="latestBlockOfStep">The sequence of the latest Block written in the run's step, if any.</param>
    public static string? Refusal(AgentRun run, Entry entry, long? latestBlockOfStep)
    {
        if (run.Kind is AgentRunKind.Review or AgentRunKind.Blocked
            || (run.Kind == AgentRunKind.StepAgent && run.Status == FeatureStatus.Implementation))
        {
            return null;
        }

        if (run.Kind == AgentRunKind.StepAgent && latestBlockOfStep is { } block && IsBlockOrAnswer(run, entry, block))
        {
            return null; // A7: the resumed step's own block and the answers to it
        }

        return run.Kind == AgentRunKind.StepAgent
            ? $"A {run.Status} step run may resolve only the block that paused its step and the answers after it."
            : $"A {run.Kind} run cannot resolve or reopen log entries.";
    }

    /// <summary>
    /// The block itself (written in the step), or a Comment after it. Answers and the unblock comment are written while the
    /// Feature is Blocked, so a Comment counts when it carries the Blocked status or the resumed step's own status.
    /// </summary>
    private static bool IsBlockOrAnswer(AgentRun run, Entry entry, long block) =>
        entry.Sequence == block
            ? entry.Status == run.Status
            : entry.Sequence > block && entry.Type == LogType.Comment && (entry.Status == FeatureStatus.Blocked || entry.Status == run.Status);
}
