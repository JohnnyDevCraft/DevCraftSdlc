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
}
