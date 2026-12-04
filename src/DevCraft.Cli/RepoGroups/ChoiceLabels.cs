namespace DevCraft.Cli.RepoGroups;

/// <summary>
/// Labels for a Select over API records. Names can repeat, so a repeated name gets a short id suffix; callers map the
/// chosen label back to the record, never by name alone.
/// </summary>
public static class ChoiceLabels
{
    public static IReadOnlyList<(string Label, T Item)> For<T>(IEnumerable<T> items, Func<T, string> name, Func<T, Guid> id)
    {
        List<T> list = items.ToList();
        HashSet<string> repeated = list.GroupBy(name, StringComparer.Ordinal).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet(StringComparer.Ordinal);
        return list.Select(item => (repeated.Contains(name(item)) ? $"{name(item)} ({id(item).ToString()[..8]})" : name(item), item)).ToList();
    }

    /// <summary>The labels with <paramref name="first"/> moved to the front, so editing offers the current value first.</summary>
    public static IReadOnlyList<(string Label, T Item)> CurrentFirst<T>(IReadOnlyList<(string Label, T Item)> labels, Func<T, bool> first) =>
        labels.Where(l => first(l.Item)).Concat(labels.Where(l => !first(l.Item))).ToList();
}
