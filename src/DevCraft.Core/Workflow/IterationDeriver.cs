using DevCraft.Core.Domain;

namespace DevCraft.Core.Workflow;

/// <summary>
/// Proves implementation iterations from a legacy log (WI-132 TASK-061, R3.2): iteration 1 starts after the Analysis
/// step completes; each return from Approval starts the next, and the return comment belongs to the iteration it
/// starts. A history with an undated entry, or whose statuses do not follow those rules, is unknown: nothing is guessed.
/// </summary>
public static class IterationDeriver
{
    /// <summary>One log entry, in log order.</summary>
    public sealed record Entry(LogType Type, FeatureStatus Status, DateTime? LogDate);

    /// <summary>The iteration of each entry and the Feature's current iteration.</summary>
    public sealed record Result(IReadOnlyList<int?> Entries, int? Current);

    /// <summary>Null when the history does not prove the iterations.</summary>
    public static Result? Derive(IReadOnlyList<Entry> entries, FeatureStatus currentStatus)
    {
        if (entries.Any(e => e.LogDate is null))
        {
            return null;
        }

        var iterations = new int?[entries.Count];
        int? iteration = null;
        var inApproval = false;
        for (var i = 0; i < entries.Count; i++)
        {
            var entry = entries[i];
            if (inApproval && entry.Status == FeatureStatus.Implementation)
            {
                if (!Return(entries, iterations, i, ref iteration))
                {
                    return null;
                }

                inApproval = false;
            }

            if (iteration is null && entry.Status == FeatureStatus.Implementation)
            {
                return null; // Implementation work with no recorded entry into Implementation
            }

            iterations[i] = iteration;
            if (entry.Type == LogType.Complete && entry.Status == FeatureStatus.Analysis)
            {
                iteration = 1;
            }
            else if (entry.Type == LogType.Complete && entry.Status == FeatureStatus.Implementation)
            {
                inApproval = true;
            }
        }

        if (inApproval && currentStatus == FeatureStatus.Implementation && !Return(entries, iterations, entries.Count, ref iteration))
        {
            return null;
        }

        return new Result(iterations, iteration);
    }

    /// <summary>Starts the next iteration at the last Approval comment before <paramref name="index"/>.</summary>
    private static bool Return(IReadOnlyList<Entry> entries, int?[] iterations, int index, ref int? iteration)
    {
        var comment = -1;
        for (var j = index - 1; j >= 0 && entries[j].Status != FeatureStatus.Implementation; j--)
        {
            if (entries[j].Type == LogType.Comment && entries[j].Status == FeatureStatus.Approval)
            {
                comment = j;
                break;
            }
        }

        if (comment < 0 || iteration is null)
        {
            return false;
        }

        iteration++;
        for (var j = comment; j < index; j++)
        {
            iterations[j] = iteration;
        }

        return true;
    }
}
