namespace DevCraft.Core.FeatureReads;

/// <summary>A resource's served text, whole or as a chunk; read on from <see cref="NextOffset"/> while <see cref="HasMore"/>.</summary>
public sealed record ResourceRead(string Kind, string Id, string Name, int Offset, int Length, int TotalLength, int NextOffset, bool HasMore, string Content);
