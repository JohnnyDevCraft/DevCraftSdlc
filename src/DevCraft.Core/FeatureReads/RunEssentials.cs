using DevCraft.Core.Domain;

namespace DevCraft.Core.FeatureReads;

/// <summary>The run the bootstrap was built for, or the Feature's active run.</summary>
public sealed record RunEssentials(Guid Id, AgentRunKind Kind, FeatureStatus? Status, DateTime StartedAt);
