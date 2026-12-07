namespace DevCraft.Core.FeatureReads;

/// <summary>
/// Where the current-cycle handoff is, with its summary when the bootstrap could resolve it: how many entries it lists,
/// whether its boundary is certain, the operator's return instruction and the newest log entry.
/// </summary>
public sealed record HandoffLink(string Path, int? ItemCount = null, bool? BoundaryCertain = null, Guid? ReturnInstructionId = null, Guid? NewestLogId = null);
