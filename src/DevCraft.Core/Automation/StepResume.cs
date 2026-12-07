namespace DevCraft.Core.Automation;

/// <summary>
/// A step run that resumes after its Feature was unblocked (WI-133 R3.3, R5.8): the Block entry it resumes from. Its
/// prompt tells the agent to read that block, its resolution and the operator's answers before it continues.
/// </summary>
public sealed record StepResume(Guid BlockEntryId, DateTime? BlockedAt);
