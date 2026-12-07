using System.Text;
using System.Text.Json;
using DevCraft.Core.FeatureReads;

namespace DevCraft.Core.Tests.FeatureReads;

public class ChunkPlannerTests
{
    private const int Budget = 1_000;

    public static TheoryData<string> WorstCaseTexts => new()
    {
        new string('a', 5_000),
        new string('"', 5_000),
        new string('\u0001', 5_000),
        string.Concat(Enumerable.Repeat("😀", 2_500)),
    };

    [Theory]
    [MemberData(nameof(WorstCaseTexts))]
    public void ASerializedChunkNeverExceedsItsByteBudget(string text)
    {
        foreach (var chunk in ReadAll(text, Budget))
        {
            var serialized = JsonSerializer.Serialize(chunk.Content, ServiceJson.Options);
            Assert.True(Encoding.UTF8.GetByteCount(serialized) <= Budget, $"Chunk at {chunk.Offset} is {Encoding.UTF8.GetByteCount(serialized)} bytes.");
        }
    }

    [Fact]
    public void ChunksRebuildTheTextExactly()
    {
        var text = ChunkText.Mixed(20_000);

        var rebuilt = string.Concat(ReadAll(text, Budget).Select(c => c.Content));

        Assert.Equal(text, rebuilt, StringComparer.Ordinal);
        Assert.Equal(Encoding.UTF8.GetBytes(text), Encoding.UTF8.GetBytes(rebuilt));
    }

    [Fact]
    public void AChunkNeverEndsBetweenSurrogateHalves()
    {
        for (var padding = 0; padding < 12; padding++)
        {
            var text = new string('a', padding) + string.Concat(Enumerable.Repeat("😀b", 400));

            foreach (var chunk in ReadAll(text, 100))
            {
                Assert.False(chunk.Content.Length > 0 && char.IsHighSurrogate(chunk.Content[^1]), $"Chunk at {chunk.Offset} ends with a high surrogate.");
                Assert.False(chunk.Content.Length > 0 && char.IsLowSurrogate(chunk.Content[0]), $"Chunk at {chunk.Offset} starts with a low surrogate.");
            }
        }
    }

    [Theory]
    [InlineData(-1, null)]
    [InlineData(11, null)]
    [InlineData(0, 0)]
    [InlineData(0, -5)]
    [InlineData(2, null)]
    public void BadArgumentsAreRejected(int offset, int? length)
    {
        const string text = "a😀bcdefgh"; // 10 units; offset 2 is the low surrogate

        var ok = ChunkPlanner.TryPlan(text, offset, length, Budget, out _, out var error);

        Assert.False(ok);
        Assert.False(string.IsNullOrEmpty(error));
    }

    [Fact]
    public void AnOffsetAtTheEndGivesAnEmptyFinalChunk()
    {
        var ok = ChunkPlanner.TryPlan("abc", 3, null, Budget, out var chunk, out _);

        Assert.True(ok);
        Assert.Equal("", chunk.Content);
        Assert.False(chunk.HasMore);
        Assert.Equal(3, chunk.NextOffset);
    }

    [Fact]
    public void ARequestedLengthBelowTheBudgetIsHonored()
    {
        ChunkPlanner.TryPlan(new string('a', 500), 10, 25, Budget, out var chunk, out _);

        Assert.Equal(25, chunk.Length);
        Assert.Equal(35, chunk.NextOffset);
        Assert.True(chunk.HasMore);
    }

    [Fact]
    public void ARequestedLengthAboveTheBudgetIsCapped()
    {
        ChunkPlanner.TryPlan(new string('a', 5_000), 0, 4_000, Budget, out var chunk, out _);

        Assert.True(chunk.Length < 4_000);
        Assert.True(Encoding.UTF8.GetByteCount(JsonSerializer.Serialize(chunk.Content, ServiceJson.Options)) <= Budget);
    }

    internal static List<TextChunk> ReadAll(string text, int budget)
    {
        var chunks = new List<TextChunk>();
        var offset = 0;
        while (true)
        {
            Assert.True(ChunkPlanner.TryPlan(text, offset, null, budget, out var chunk, out var error), error);
            chunks.Add(chunk);
            Assert.Equal(text.Length, chunk.TotalLength);
            if (!chunk.HasMore)
            {
                return chunks;
            }

            Assert.True(chunk.NextOffset > offset, "The planner made no progress.");
            offset = chunk.NextOffset;
        }
    }
}
