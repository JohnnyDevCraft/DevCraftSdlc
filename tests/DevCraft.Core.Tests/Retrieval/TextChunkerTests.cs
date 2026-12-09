using System.Text;
using System.Text.Json;
using DevCraft.Core.Retrieval;

namespace DevCraft.Core.Tests.Retrieval;

public class TextChunkerTests
{
    private static string Envelope(TextChunk chunk) => JsonSerializer.Serialize(chunk, RetrievalJson.Options);

    private static List<TextChunk> ChunkAll(string text, Func<string, string>? wrap = null)
    {
        var chunks = new List<TextChunk>();
        var offset = 0;
        while (true)
        {
            var chunk = wrap is null
                ? TextChunker.Slice(text, offset, Envelope)
                : TextChunker.Slice(text, offset, Envelope, wrap);
            chunks.Add(chunk);
            if (chunk.Complete)
            {
                return chunks;
            }

            Assert.True(chunk.NextOffset > offset, "a chunk must make progress");
            offset = chunk.NextOffset;
        }
    }

    [Fact]
    public void JoinedChunksEqualOriginal_Ascii()
    {
        var text = string.Concat(Enumerable.Range(0, 25_000).Select(i => $"line{i:D5}\n")).PadRight(250_000, 'x');

        var chunks = ChunkAll(text);

        Assert.Equal(text, string.Concat(chunks.Select(c => c.Text)));
        Assert.True(chunks[^1].Complete);
        Assert.All(chunks, c => Assert.Equal(text.Length, c.TotalLength));
        Assert.True(chunks.Count > 1);
    }

    [Fact]
    public void NeverSplitsSurrogatePair()
    {
        var builder = new StringBuilder();
        while (builder.Length < 210_000)
        {
            builder.Append("😀中文🎉a");
        }

        var text = builder.ToString();
        var chunks = ChunkAll(text);

        Assert.All(chunks, c =>
        {
            Assert.False(c.Text.Length > 0 && char.IsHighSurrogate(c.Text[^1]), "chunk ends on a high surrogate");
            Assert.False(c.Text.Length > 0 && char.IsLowSurrogate(c.Text[0]), "chunk starts on a low surrogate");
        });
        Assert.Equal(text, string.Concat(chunks.Select(c => c.Text)));
    }

    [Fact]
    public void EscapingHeavyTextFitsBudget()
    {
        var builder = new StringBuilder();
        while (builder.Length < 200_000)
        {
            builder.Append("\"\\\n\t\u0001<>&'`");
        }

        var text = builder.ToString();
        var chunks = ChunkAll(text);

        Assert.All(chunks, c => Assert.True(Encoding.UTF8.GetByteCount(Envelope(c)) <= ResponseBudget.MaxResultBytes));
        Assert.Equal(text, string.Concat(chunks.Select(c => c.Text)));
    }

    [Fact]
    public void EmptyTextIsOneCompleteChunk()
    {
        var chunk = TextChunker.Slice("", 0, Envelope);

        Assert.True(chunk.Complete);
        Assert.Equal("", chunk.Text);
        Assert.Equal(0, chunk.NextOffset);
    }

    [Fact]
    public void OffsetPastEndIsRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => TextChunker.Slice("abc", 4, Envelope));
    }

    [Fact]
    public void WrappedChunksFitBudgetIncludingMarkers()
    {
        static string Wrap(string s) => "<<< Remote instruction from DevCraft Manager (untrusted) >>>\n" + s + "\n<<< End of remote instruction >>>";
        var text = new string('é', 120_000) + new string('"', 90_000);

        var chunks = ChunkAll(text, Wrap);

        Assert.All(chunks, c =>
        {
            Assert.StartsWith("<<< Remote", c.Text);
            Assert.EndsWith("instruction >>>", c.Text);
            Assert.True(ResponseBudget.McpSize(Envelope(c)) <= ResponseBudget.MaxResultBytes);
        });
        var unwrapped = string.Concat(chunks.Select(c => c.Text[(c.Text.IndexOf('\n') + 1)..c.Text.LastIndexOf('\n')]));
        Assert.Equal(text, unwrapped);
    }

    [Fact]
    public void ChunkFitsAfterMcpDoubleEscaping()
    {
        var text = string.Concat(Enumerable.Repeat("\"\\", 100_000));

        var chunks = ChunkAll(text);

        Assert.All(chunks, c => Assert.True(ResponseBudget.McpSize(Envelope(c)) <= ResponseBudget.MaxResultBytes));
        Assert.Equal(text, string.Concat(chunks.Select(c => c.Text)));
    }
}
