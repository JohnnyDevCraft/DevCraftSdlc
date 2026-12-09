namespace DevCraft.Core.Api.Contracts;

/// <summary>
/// One chunk of a log entry or resource (WI-132 R2.5-R2.7). Offsets count UTF-16 code units of the served text; joining
/// the text of every chunk in order gives it exactly. For Manager-origin text each chunk carries its own untrusted
/// markers, and the joined inner text equals the neutralized text. <see cref="Next"/> is the URL of the next chunk and is
/// null on the last one.
/// </summary>
public sealed record ResourceChunk(
    string Id,
    string Type,
    string Name,
    string Revision,
    int Offset,
    int NextOffset,
    int TotalLength,
    bool Complete,
    string? Origin,
    string? Next,
    ResourceChunkMetadata? Metadata,
    string Text);
