namespace DevCraft.Core.FeatureReads;

/// <summary>
/// The current-cycle handoff (WI-8 R6): the boundary and why, the operator's return instruction, the newest entry to
/// re-check before reporting, and the entries to process, oldest first. Follow <see cref="NextCursor"/> while
/// <see cref="HasMore"/> is true.
/// </summary>
public sealed record HandoffPage(
    Guid? RunId,
    string RunKind,
    Guid? BoundaryLogId,
    bool BoundaryCertain,
    string BoundaryReason,
    Guid? ReturnInstructionId,
    Guid? RunStartLogId,
    Guid? NewestLogId,
    int ItemCount,
    IReadOnlyList<HandoffItem> Items,
    bool HasMore,
    string? NextCursor,
    BudgetInfo Budget);
