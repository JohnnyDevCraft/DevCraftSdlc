using DevCraft.Core.Api.Contracts;

namespace DevCraft.Cli.Library;

/// <summary>Client-side library search: every word of the text must appear in the name or the content, ignoring case (TASK-063).</summary>
public static class LibrarySearch
{
    public static List<LibraryItemView> Filter(IEnumerable<LibraryItemView> items, string? text)
    {
        string[] words = (text ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return items
            .Where(item => words.All(word =>
                item.Name.Contains(word, StringComparison.OrdinalIgnoreCase)
                || (item.Content ?? "").Contains(word, StringComparison.OrdinalIgnoreCase)))
            .ToList();
    }
}
