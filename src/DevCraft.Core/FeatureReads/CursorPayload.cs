namespace DevCraft.Core.FeatureReads;

/// <summary>The signed part of a cursor: version, key ID, Feature, filter hash, date ticks (or null) and log ID.</summary>
internal sealed record CursorPayload(int V, string K, Guid F, string H, long? D, Guid I);
