namespace DevCraft.Core.FeatureReads;

/// <summary>
/// One piece of a text. Offsets and lengths are UTF-16 code units of the served text (WI-8 D2); read on from
/// <see cref="NextOffset"/> until <see cref="HasMore"/> is false.
/// </summary>
public sealed record TextChunk(int Offset, int Length, int TotalLength, int NextOffset, bool HasMore, string Content);
