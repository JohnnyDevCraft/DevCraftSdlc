namespace DevCraft.Core.Retrieval;

/// <summary>
/// Slices text into chunks whose serialized response fits the budget (WI-132 R2.6, R2.7). The size is measured on the
/// real serialized envelope, so escaping and wrappers are counted; a chunk never ends inside a surrogate pair.
/// </summary>
public static class TextChunker
{
    /// <summary>The largest chunk from <paramref name="offset"/> whose envelope fits the budget.</summary>
    public static TextChunk Slice(string text, int offset, Func<TextChunk, string> serialize, int budgetBytes = ResponseBudget.MaxResultBytes) =>
        Slice(text, offset, serialize, wrap: null, budgetBytes);

    /// <summary>
    /// As <see cref="Slice(string, int, Func{TextChunk, string}, int)"/>, with each chunk's text wrapped (for example in
    /// the untrusted-remote markers) before it is measured. Offsets still count the unwrapped text.
    /// </summary>
    public static TextChunk Slice(string text, int offset, Func<TextChunk, string> serialize, Func<string, string>? wrap, int budgetBytes = ResponseBudget.MaxResultBytes)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(offset, text.Length);
        var revision = ContentRevision.Of(text);

        TextChunk Build(int length)
        {
            var end = offset + length;
            var slice = text.Substring(offset, length);
            return new TextChunk(offset, end, text.Length, revision, end == text.Length, wrap is null ? slice : wrap(slice));
        }

        bool Fits(int length) => ResponseBudget.Fits(serialize(Build(length)), budgetBytes);

        var remaining = text.Length - offset;
        if (Fits(remaining))
        {
            return Build(remaining);
        }

        // Largest length that fits: binary search on the measured envelope.
        int low = 0, high = remaining;
        while (low < high)
        {
            var mid = low + ((high - low + 1) / 2);
            if (Fits(Safe(text, offset, mid)))
            {
                low = mid;
            }
            else
            {
                high = mid - 1;
            }
        }

        var length = Safe(text, offset, low);
        if (length == 0)
        {
            // Not even one character fits: the envelope alone is too large. Take one code point so the reader
            // always progresses, rather than looping forever.
            length = Math.Min(remaining, char.IsHighSurrogate(text[offset]) && remaining > 1 ? 2 : 1);
        }

        return Build(length);
    }

    /// <summary>Shortens a length by one when it would end between the two halves of a surrogate pair.</summary>
    private static int Safe(string text, int offset, int length)
    {
        var end = offset + length;
        return length > 0 && end < text.Length && char.IsHighSurrogate(text[end - 1]) && char.IsLowSurrogate(text[end]) ? length - 1 : length;
    }
}
