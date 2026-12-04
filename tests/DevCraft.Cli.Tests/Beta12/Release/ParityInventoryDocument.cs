using System.Text.RegularExpressions;

namespace DevCraft.Cli.Tests.Beta12.Release;

/// <summary>
/// Reads <c>docs/parity-inventory.md</c>: the five-column parity tables (control, API call, CLI equivalent, test, status)
/// and the three-column disposition table (existing, disposition, new location or message).
/// </summary>
internal static partial class ParityInventoryDocument
{
    public const string DispositionHeading = "## Disposition of existing CLI commands and menu actions";

    public static string Read() => File.ReadAllText(Path.Combine(SourceTree.Root(), "docs", "parity-inventory.md"));

    public static IReadOnlyList<InventoryRow> ParityRows(string markdown)
    {
        List<InventoryRow> rows = [];
        string section = string.Empty;
        foreach (string line in BeforeDisposition(markdown))
        {
            if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                section = line[3..].Trim();
                continue;
            }

            string[]? cells = Cells(line);
            if (cells is not { Length: 5 } || IsHeaderOrRule(cells))
            {
                continue;
            }

            rows.Add(new InventoryRow(section, cells[0], Endpoints(cells[1]), cells[2], TestNames(cells[3]), cells[4]));
        }

        return rows;
    }

    /// <summary>The disposition rows as (existing, disposition, new location or message).</summary>
    public static IReadOnlyList<(string Existing, string Disposition, string Location)> DispositionRows(string markdown)
    {
        int start = markdown.IndexOf(DispositionHeading, StringComparison.Ordinal);
        Assert.True(start >= 0, "The disposition table heading is missing.");
        return [.. markdown[start..].Split('\n')
            .Select(Cells)
            .Where(cells => cells is { Length: 3 } && !IsHeaderOrRule(cells))
            .Select(cells => (cells![0], cells[1], cells[2]))];
    }

    private static IEnumerable<string> BeforeDisposition(string markdown)
    {
        int end = markdown.IndexOf(DispositionHeading, StringComparison.Ordinal);
        return (end >= 0 ? markdown[..end] : markdown).Split('\n').Select(l => l.TrimEnd('\r'));
    }

    private static string[]? Cells(string line)
    {
        string trimmed = line.Trim();
        if (!trimmed.StartsWith('|') || !trimmed.EndsWith('|'))
        {
            return null;
        }

        return [.. trimmed[1..^1].Split('|').Select(c => c.Trim())];
    }

    private static bool IsHeaderOrRule(string[] cells) =>
        cells.All(c => c.Trim('-', ':').Length == 0)
        || cells[0] is "UI route or control" or "Existing";

    /// <summary><c>`GET /api/x/{id}`</c> and <c>`GET/POST /api/x`</c> forms inside backticks.</summary>
    private static List<ApiEndpoint> Endpoints(string cell) =>
        [.. EndpointPattern().Matches(cell)
            .SelectMany(m => m.Groups["methods"].Value.Split('/')
                .Select(method => ApiEndpoint.FromInventory(method, m.Groups["path"].Value)))];

    /// <summary>
    /// Backticked names: <c>Class.Method</c>, <c>Class</c>, or <c>.Method</c>, which continues the previous class.
    /// </summary>
    private static List<string> TestNames(string cell)
    {
        List<string> names = [];
        string? lastClass = null;
        foreach (Match m in TestPattern().Matches(cell))
        {
            string name = m.Groups[1].Value;
            if (name.StartsWith('.'))
            {
                Assert.True(lastClass is not null, $"'{name}' continues no class in: {cell}");
                name = lastClass + name;
            }

            lastClass = name.Split('.')[0];
            names.Add(name);
        }

        return names;
    }

    [GeneratedRegex(@"`(?<methods>(?:GET|POST|PUT|DELETE)(?:/(?:GET|POST|PUT|DELETE))*)\s+(?<path>/api/[^`\s]*)")]
    private static partial Regex EndpointPattern();

    [GeneratedRegex(@"`(\.?[A-Z][A-Za-z0-9_]*(?:\.[A-Za-z0-9_]+)?)`")]
    private static partial Regex TestPattern();
}
