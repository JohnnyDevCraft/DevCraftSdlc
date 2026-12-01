namespace DevCraft.Core.Automation;

/// <summary>What one loop pass found, for the board (RG-7, RG-14).</summary>
public sealed class TickReport
{
    public DateTime At { get; set; }
    public List<Guid> WaitingForCopy { get; } = [];
    public List<string> DirtyCopies { get; } = [];
    public List<string> OffBaseBranch { get; } = [];
    public List<string> ResetCopies { get; } = [];
    public List<Guid> WaitingForRepoGroup { get; } = [];
    public List<Guid> NoAgent { get; } = [];
    public List<Guid> WaitingForSlot { get; } = [];
    public List<Guid> Started { get; } = [];
    public List<string> Errors { get; } = [];

    /// <summary>Why each waiting Work Item found no Repo Group, per needed Project and group checked (AFC-5).</summary>
    public Dictionary<Guid, List<CopyBlock>> WaitReasons { get; } = [];
}

public enum CopyBlockReason
{
    Occupied,
    Dirty,
    OffBaseBranch,
    NoCopyInGroup,
    CloneFailed,
    PathNotRooted,
}

/// <summary>One reason a Repo Group could not give a Work Item a copy of one Project (AFC-5, AFC-6).</summary>
public sealed record CopyBlock(Guid ProjectId, string ProjectName, string GroupName, string? Path, CopyBlockReason Reason, string Message);
