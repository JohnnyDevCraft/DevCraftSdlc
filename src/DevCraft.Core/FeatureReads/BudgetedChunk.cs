namespace DevCraft.Core.FeatureReads;

/// <summary>
/// Plans a chunk so that the whole response around it, not just the content, fits <see cref="ResponseBudget"/>: the
/// envelope's own size is measured with the real serializer and taken off the content's budget.
/// </summary>
internal static class BudgetedChunk
{
    public static bool TryRead<T>(string text, int offset, int? length, Func<TextChunk, T> envelope, out T value, out string error)
    {
        value = default!;
        // The envelope with an empty content and the widest numbers it can carry.
        var probe = envelope(new TextChunk(offset, text.Length, text.Length, text.Length, true, ""));
        var fixedBytes = ResponseBudget.ToolTextBytes(200, "OK", ServiceJson.Serialize(probe)) - 2;
        var budget = ResponseBudget.MaxToolTextBytes - fixedBytes;
        while (true)
        {
            if (!ChunkPlanner.TryPlan(text, offset, length, budget, out var chunk, out error))
            {
                return false;
            }

            value = envelope(chunk);
            var over = ResponseBudget.ToolTextBytes(200, "OK", ServiceJson.Serialize(value)) - ResponseBudget.MaxToolTextBytes;
            if (over <= 0 || chunk.Length <= 2)
            {
                return true;
            }

            budget -= Math.Max(over, 6);
        }
    }
}
