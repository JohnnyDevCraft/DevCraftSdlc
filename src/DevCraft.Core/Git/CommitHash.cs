namespace DevCraft.Core.Git;

/// <summary>Full commit hashes: a short one could name another commit, so nothing is bound to it (WI-145 R9).</summary>
public static class CommitHash
{
    public static bool IsFull(string? text) => text is { Length: 40 or 64 } && text.All(char.IsAsciiHexDigit);

    public static bool Same(string? left, string? right) =>
        left is not null && right is not null && string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
}
