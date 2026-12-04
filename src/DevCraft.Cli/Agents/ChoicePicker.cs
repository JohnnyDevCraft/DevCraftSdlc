namespace DevCraft.Cli.Agents;

/// <summary>
/// A single choice from labelled values. Repeated labels get a number, so the answer always maps back to one value
/// (rows are told apart by value, never by label).
/// </summary>
public static class ChoicePicker
{
    public static T Pick<T>(IConsoleInteraction console, string title, IReadOnlyList<(string Label, T Value)> options)
    {
        List<(string Label, T Value)> unique = Unique(options);
        string answer = console.Select(title, unique.Select(o => o.Label).ToList());
        return unique.First(o => o.Label == answer).Value;
    }

    /// <summary>Several values; returns the chosen ones in list order.</summary>
    public static List<T> PickMany<T>(IConsoleInteraction console, string title, IReadOnlyList<(string Label, T Value)> options)
    {
        List<(string Label, T Value)> unique = Unique(options);
        HashSet<string> answers = console.SelectMany(title, unique.Select(o => o.Label).ToList()).ToHashSet(StringComparer.Ordinal);
        return unique.Where(o => answers.Contains(o.Label)).Select(o => o.Value).ToList();
    }

    /// <summary>The options with <paramref name="current"/> moved to the front, so the pre-selected answer is the current value.</summary>
    public static List<(string Label, T Value)> CurrentFirst<T>(IEnumerable<(string Label, T Value)> options, T current)
    {
        List<(string Label, T Value)> list = options.ToList();
        int index = list.FindIndex(o => EqualityComparer<T>.Default.Equals(o.Value, current));
        if (index > 0)
        {
            var item = list[index];
            list.RemoveAt(index);
            list.Insert(0, item);
        }

        return list;
    }

    private static List<(string Label, T Value)> Unique<T>(IReadOnlyList<(string Label, T Value)> options)
    {
        Dictionary<string, int> seen = new(StringComparer.Ordinal);
        List<(string Label, T Value)> result = [];
        foreach (var (label, value) in options)
        {
            string text = string.IsNullOrWhiteSpace(label) ? "(unnamed)" : label;
            int count = seen.TryGetValue(text, out int n) ? n + 1 : 1;
            seen[text] = count;
            result.Add((count == 1 ? text : $"{text} ({count})", value));
        }

        return result;
    }
}
