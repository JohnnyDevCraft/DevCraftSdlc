namespace DevCraft.Core.Workflow.AutoMerge;

/// <summary>A required reviewer as last recorded, with its name so a deleted one can still be named (WI-145 R10).</summary>
public sealed record RequiredReviewer(Guid Id, string Name);
