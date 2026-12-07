using System.Text;

namespace DevCraft.Core.FeatureReads;

/// <summary>
/// Cuts a text into chunks whose serialized JSON string fits a byte budget (WI-8 TASK-103, TASK-104). A chunk never ends
/// between the halves of a surrogate pair, so the chunks concatenate back to the exact text.
/// </summary>
public static class ChunkPlanner
{
    /// <summary>
    /// Plans the chunk that starts at <paramref name="offset"/>. <paramref name="budgetBytes"/> is the size of the
    /// serialized string value, quotes included. A requested <paramref name="length"/> is honored when it fits and capped
    /// when it does not. Returns false with a reason for a bad offset or length.
    /// </summary>
    public static bool TryPlan(string text, int offset, int? length, int budgetBytes, out TextChunk chunk, out string error)
    {
        chunk = null!;
        if (!Validate(text, offset, length, out error))
        {
            return false;
        }

        var limit = length is { } requested ? (int)Math.Min((long)offset + requested, text.Length) : text.Length;
        var end = Walk(text, offset, limit, budgetBytes);
        var content = text[offset..end];
        while (end > offset + 1 && SerializedBytes(content) > budgetBytes)
        {
            end = SafeEnd(text, offset, end - 1);
            content = text[offset..end];
        }

        chunk = new TextChunk(offset, end - offset, text.Length, end, end < text.Length, content);
        return true;
    }

    private static bool Validate(string text, int offset, int? length, out string error)
    {
        error = "";
        if (offset < 0 || offset > text.Length)
        {
            error = $"offset must be between 0 and {text.Length}.";
        }
        else if (length is <= 0)
        {
            error = "length must be a positive number of UTF-16 code units.";
        }
        else if (offset > 0 && offset < text.Length && char.IsLowSurrogate(text[offset]) && char.IsHighSurrogate(text[offset - 1]))
        {
            error = "offset falls between the two halves of a surrogate pair; use the nextOffset a previous read returned.";
        }

        return error.Length == 0;
    }

    /// <summary>The furthest end whose escaped cost stays within the budget; at least one character so reads progress.</summary>
    private static int Walk(string text, int offset, int limit, int budgetBytes)
    {
        if (offset >= limit)
        {
            return offset;
        }

        var used = 2; // the quotes
        var position = offset;
        while (position < limit)
        {
            var cost = JsonEscapeCost.Of(text[position]);
            if (used + cost > budgetBytes && position > offset)
            {
                break;
            }

            used += cost;
            position++;
        }

        // Never end on the high half of a pair, unless that would leave the chunk empty.
        if (position > offset + 1 || (position == offset + 1 && !char.IsHighSurrogate(text[offset])))
        {
            return SafeEnd(text, offset, position);
        }

        return Math.Min(limit, offset + (char.IsHighSurrogate(text[offset]) && offset + 1 < text.Length ? 2 : 1));
    }

    /// <summary>Moves an end back one unit when it would separate a high surrogate from its low half.</summary>
    internal static int SafeEnd(string text, int offset, int end)
    {
        if (end > offset + 1 && end < text.Length && char.IsHighSurrogate(text[end - 1]) && char.IsLowSurrogate(text[end]))
        {
            return end - 1;
        }

        return end;
    }

    private static int SerializedBytes(string content) => Encoding.UTF8.GetByteCount(ServiceJson.Serialize(content));
}
