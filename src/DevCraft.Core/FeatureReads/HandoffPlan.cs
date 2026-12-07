using DevCraft.Core.Domain;

namespace DevCraft.Core.FeatureReads;

/// <summary>The resolved handoff: the run it is for, its boundary and every entry to process, oldest first.</summary>
internal sealed record HandoffPlan(
    Guid? RunId,
    string RunKind,
    Guid? BoundaryLogId,
    bool BoundaryCertain,
    string BoundaryReason,
    Guid? ReturnInstructionId,
    Guid? RunStartLogId,
    Guid? NewestLogId,
    IReadOnlyList<HandoffEntry> Entries)
{
    /// <summary>Identifies this handoff for its cursors, so a cursor from another run or boundary is refused.</summary>
    public string FilterHash() => $"handoff|{RunId}|{RunKind}|{BoundaryLogId}";

    public static string KindName(AgentRunKind? kind, FeatureStatus status) => kind?.ToString() ?? $"{status} (no run)";
}
