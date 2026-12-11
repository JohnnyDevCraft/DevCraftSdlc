using Microsoft.Extensions.Logging;

namespace DevCraft.Core.Automation;

/// <summary>What one loop pass found, for the board (RG-7, RG-14).</summary>
public sealed class TickReport
{
    public DateTime At { get; set; }
    public List<Guid> WaitingForCopy { get; } = [];
    public List<string> DirtyCopies { get; } = [];
    public List<string> OffBaseBranch { get; } = [];
    public List<string> ResetCopies { get; } = [];

    /// <summary>Copies that could not be recycled; they stay quarantined. Not errors: they do not raise the log level (D8).</summary>
    public List<CleanupFailure> CleanupFailures { get; } = [];

    /// <summary>Copies that were Failed and are now verified back on their base branch.</summary>
    public List<string> RecoveredCopies { get; } = [];
    public List<Guid> WaitingForRepoGroup { get; } = [];
    public List<Guid> NoAgent { get; } = [];
    public List<Guid> WaitingForSlot { get; } = [];
    public List<Guid> Started { get; } = [];
    public List<string> Errors { get; } = [];

    /// <summary>The built-in agent did not resolve; the service should rescan agent systems (R10, TASK-018).</summary>
    public bool RescanAgents { get; set; }

    /// <summary>When the next stop step falls due (a settle or grace period ending), so the loop does not wait its full interval (TASK-051).</summary>
    public TimeSpan? WakeAfter { get; set; }

    /// <summary>Why each waiting Work Item found no Repo Group, per needed Project and group checked (AFC-5).</summary>
    public Dictionary<Guid, List<CopyBlock>> WaitReasons { get; } = [];

    /// <summary>Warning with errors, Information when runs started, otherwise Trace so idle ticks stay out of the log (ANALYSIS-008).</summary>
    public LogLevel LogLevel => Errors.Count > 0 ? LogLevel.Warning : Started.Count > 0 ? LogLevel.Information : LogLevel.Trace;

    public string Summary()
    {
        var parts = new List<string> { $"started {Started.Count}" };
        if (WaitingForCopy.Count > 0)
        {
            parts.Add($"waiting for a copy {WaitingForCopy.Count}");
        }

        if (WaitingForSlot.Count > 0)
        {
            parts.Add($"waiting for a slot {WaitingForSlot.Count}");
        }

        if (CleanupFailures.Count > 0)
        {
            parts.Add($"copies failing cleanup {CleanupFailures.Count}");
        }

        var text = "Automation pass: " + string.Join(", ", parts) + ".";
        return Errors.Count == 0 ? text : text + " Errors: " + string.Join(" | ", Errors);
    }
}

public enum CopyBlockReason
{
    Occupied,
    Dirty,
    OffBaseBranch,
    NoCopyInGroup,
    CloneFailed,
    PathNotRooted,

    /// <summary>The copy's folder is not there; the allocator clones it, a read-only view only reports it.</summary>
    Missing,

    /// <summary>The copy's last Feature completed and the copy has not been verified back on its base branch yet.</summary>
    CleanupPending,

    /// <summary>Recycling the copy failed; the stored error says how to fix it.</summary>
    CleanupFailed,

    /// <summary>The operator locked the copy's Repo Group (WI-143 R4.5): nothing new is assigned there until unlock.</summary>
    GroupLocked,
}

/// <summary>One reason a Repo Group could not give a Work Item a copy of one Project (AFC-5, AFC-6).</summary>
public sealed record CopyBlock(Guid ProjectId, string ProjectName, string GroupName, string? Path, CopyBlockReason Reason, string Message);
