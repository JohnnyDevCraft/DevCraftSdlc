namespace DevCraft.Core.Workflow.AutoMerge;

/// <summary>A required reviewer and its latest result at the current head (WI-145 R8, R11).</summary>
public sealed record ReviewerState(Guid Id, string Name, ReviewerResult Result);
