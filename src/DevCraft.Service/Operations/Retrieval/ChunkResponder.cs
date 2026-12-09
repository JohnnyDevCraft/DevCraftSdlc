using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Retrieval;

namespace DevCraft.Service.Operations.Retrieval;

/// <summary>
/// Serves one chunk of a served text through the shared chunker (WI-132 R2.5-R2.8, R2.11): the text is already
/// neutralized when it came from Manager, each chunk is wrapped on its own, and a request for an older revision is
/// refused rather than mixed.
/// </summary>
public static class ChunkResponder
{
    /// <summary>The chunk, or a refusal; <paramref name="nextUrl"/> builds the next chunk's URL from its offset and revision.</summary>
    public static (ResourceChunk? Chunk, IResult? Refusal) Slice(
        string id,
        string type,
        string name,
        string served,
        string? origin,
        int offset,
        string? revision,
        string rereadUrl,
        Func<int, string, string> nextUrl,
        ResourceChunkMetadata? metadata = null)
    {
        var current = ContentRevision.Of(served);
        if (!string.IsNullOrEmpty(revision) && revision != current)
        {
            return (null, RetrievalResults.Stale(
                $"{name} changed since that chunk was served (revision {revision}, now {current}). Read it again from the first chunk; do not join chunks of different revisions.",
                rereadUrl));
        }

        if (offset < 0 || offset > served.Length)
        {
            return (null, RetrievalResults.Bad($"Offset {offset} is outside {name} (length {served.Length})."));
        }

        ResourceChunk Build(TextChunk chunk) => new(
            id, type, name, chunk.Revision, chunk.Offset, chunk.NextOffset, chunk.TotalLength, chunk.Complete,
            origin, chunk.Complete ? null : nextUrl(chunk.NextOffset, chunk.Revision), metadata, chunk.Text);

        var slice = TextChunker.Slice(served, offset, c => RetrievalJson.Serialize(Build(c)), s => LogText.Wrap(s, origin));
        return (Build(slice), null);
    }
}
