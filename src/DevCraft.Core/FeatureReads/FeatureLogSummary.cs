namespace DevCraft.Core.FeatureReads;

/// <summary>How many log entries a Feature has and which is the newest, so an agent can see that new ones arrived.</summary>
public sealed record FeatureLogSummary(int Count, Guid? NewestLogId, DateTime? NewestLogDate);
