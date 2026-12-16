namespace DevCraft.Cli.Menus;

/// <summary>
/// Makes picker labels distinct so a chosen label maps back to exactly one item. A label shared by two items, or equal to a
/// reserved choice such as "Back", gets a short form of its item's key appended; if that still collides, the whole key, and
/// then the item's position. Labels that are already unique are left as they are.
/// </summary>
public static class DistinctChoiceLabels
{
    private const int ShortKeyLength = 8;

    /// <summary>Returns one label per item, in the items' order, with no two equal and none equal to a reserved choice.</summary>
    public static List<string> Make(IReadOnlyList<(string Label, string Key)> items, IReadOnlyCollection<string>? reserved = null)
    {
        var reservedSet = new HashSet<string>(reserved ?? [], StringComparer.Ordinal);
        var counts = items.GroupBy(i => i.Label, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
        var taken = new HashSet<string>(reservedSet, StringComparer.Ordinal);
        taken.UnionWith(items.Select(i => i.Label).Where(l => counts[l] == 1 && !reservedSet.Contains(l)));
        var labels = new List<string>(items.Count);
        for (int index = 0; index < items.Count; index++)
        {
            (string label, string key) = items[index];
            if (counts[label] == 1 && !reservedSet.Contains(label))
            {
                labels.Add(label);
                continue;
            }

            string chosen = First(taken, $"{label} [{Short(key)}]", $"{label} [{key}]", $"{label} [{key} #{index + 1}]");
            taken.Add(chosen);
            labels.Add(chosen);
        }

        return labels;
    }

    private static string Short(string key) => key.Length <= ShortKeyLength ? key : key[..ShortKeyLength];

    private static string First(HashSet<string> taken, params string[] candidates) =>
        candidates.FirstOrDefault(c => !taken.Contains(c)) ?? candidates[^1];
}
