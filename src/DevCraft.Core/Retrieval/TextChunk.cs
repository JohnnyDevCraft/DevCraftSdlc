namespace DevCraft.Core.Retrieval;

/// <summary>
/// One slice of a text resource. Offsets count UTF-16 code units of the unwrapped text; joining every chunk's
/// unwrapped text in order gives the full text exactly.
/// </summary>
public sealed record TextChunk(int Offset, int NextOffset, int TotalLength, string Revision, bool Complete, string Text);
