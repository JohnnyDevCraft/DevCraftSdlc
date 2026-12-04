namespace DevCraft.Cli.Projects;

/// <summary>Replaces or appends one <c>## heading</c> section of a Markdown document.</summary>
public static class MarkdownSection
{
    public static string Upsert(string? document, string heading, string body)
    {
        string text = (document ?? "").Replace("\r\n", "\n", StringComparison.Ordinal).TrimEnd();
        string section = $"## {heading}\n\n{body.Trim()}";
        List<string> lines = text.Length == 0 ? [] : text.Split('\n').ToList();
        int start = lines.FindIndex(l => l.Trim().Equals($"## {heading}", StringComparison.OrdinalIgnoreCase));
        if (start < 0)
        {
            return text.Length == 0 ? section : $"{text}\n\n{section}";
        }

        int end = lines.FindIndex(start + 1, l => l.StartsWith("# ", StringComparison.Ordinal) || l.StartsWith("## ", StringComparison.Ordinal));
        List<string> before = lines.Take(start).ToList();
        List<string> after = end < 0 ? [] : lines.Skip(end).ToList();
        string head = string.Join('\n', before).TrimEnd();
        string tail = string.Join('\n', after).Trim();
        return string.Join("\n\n", new[] { head, section, tail }.Where(p => p.Length > 0));
    }

    /// <summary>Removes the <c>## heading</c> section wherever it is and appends the new one at the end (R4.11).</summary>
    public static string UpsertLast(string? document, string heading, string body)
    {
        string text = (document ?? "").Replace("\r\n", "\n", StringComparison.Ordinal).TrimEnd();
        List<string> lines = text.Length == 0 ? [] : text.Split('\n').ToList();
        int start = lines.FindIndex(l => l.Trim().Equals($"## {heading}", StringComparison.OrdinalIgnoreCase));
        if (start >= 0)
        {
            int end = lines.FindIndex(start + 1, l => l.StartsWith("# ", StringComparison.Ordinal) || l.StartsWith("## ", StringComparison.Ordinal));
            string head = string.Join('\n', lines.Take(start)).TrimEnd();
            string tail = end < 0 ? "" : string.Join('\n', lines.Skip(end)).Trim();
            text = string.Join("\n\n", new[] { head, tail }.Where(p => p.Length > 0));
        }

        string section = $"## {heading}\n\n{body.Trim()}";
        return text.Length == 0 ? section : $"{text}\n\n{section}";
    }

    /// <summary>The body of the <c>## heading</c> section, or null when there is none.</summary>
    public static string? Read(string? document, string heading)
    {
        List<string> lines = (document ?? "").Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n').ToList();
        int start = lines.FindIndex(l => l.Trim().Equals($"## {heading}", StringComparison.OrdinalIgnoreCase));
        if (start < 0)
        {
            return null;
        }

        int end = lines.FindIndex(start + 1, l => l.StartsWith("# ", StringComparison.Ordinal) || l.StartsWith("## ", StringComparison.Ordinal));
        return string.Join('\n', lines.Skip(start + 1).Take((end < 0 ? lines.Count : end) - start - 1)).Trim();
    }
}
