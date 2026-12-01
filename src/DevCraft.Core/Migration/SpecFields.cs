using System.Text.RegularExpressions;

namespace DevCraft.Core.Migration;

/// <summary>Work Item fields found in a Version 1 <c>spec.md</c> (DB-15). Missing values are null.</summary>
public sealed record SpecFieldValues(
    string? Title,
    string? Source,
    string? Id,
    string? Url,
    string? Summary,
    string? Overview,
    string? ReproSteps,
    string? AcceptanceCriteria);

public static partial class SpecFields
{
    public static readonly SpecFieldValues Empty = new(null, null, null, null, null, null, null, null);

    private static readonly HashSet<string> Placeholders = new(StringComparer.OrdinalIgnoreCase)
    {
        "none", "n/a", "na", "null", "-", "tbd", "pending", "not set", "(none)",
    };

    public static SpecFieldValues Read(string markdown)
    {
        var text = markdown.Replace("\r\n", "\n");
        var workItem = Section(text, h => h.Equals("Work Item", StringComparison.OrdinalIgnoreCase), level: 2);
        return new SpecFieldValues(
            Bullet(workItem, "Work Item Title"),
            Bullet(workItem, "Work Item Source"),
            Bullet(workItem, "Work Item ID"),
            Bullet(workItem, "Work Item URL"),
            Bullet(workItem, "Work Item Summary"),
            Section(text, h => h.Equals("Overview", StringComparison.OrdinalIgnoreCase), level: 2),
            Section(text, h => Reproduction().IsMatch(h), level: null),
            Section(text, h => h.Equals("Acceptance Criteria", StringComparison.OrdinalIgnoreCase), level: 2));
    }

    /// <summary>
    /// The body of the first heading that matches, up to the next heading of the same or a higher level. A null level
    /// matches headings of level 2 or 3.
    /// </summary>
    private static string? Section(string text, Func<string, bool> matches, int? level)
    {
        var lines = text.Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var heading = Heading().Match(lines[i]);
            if (!heading.Success)
            {
                continue;
            }

            var depth = heading.Groups[1].Value.Length;
            if ((level is int wanted ? depth != wanted : depth is < 2 or > 3) || !matches(heading.Groups[2].Value.Trim()))
            {
                continue;
            }

            var body = new List<string>();
            for (var j = i + 1; j < lines.Length; j++)
            {
                var next = Heading().Match(lines[j]);
                if (next.Success && next.Groups[1].Value.Length <= depth)
                {
                    break;
                }

                body.Add(lines[j]);
            }

            var result = string.Join('\n', body).Trim();
            return result.Length == 0 ? null : result;
        }

        return null;
    }

    private static string? Bullet(string? section, string label)
    {
        if (section is null)
        {
            return null;
        }

        foreach (var line in section.Split('\n'))
        {
            var match = Regex.Match(line, $@"^\s*[-*]\s*{Regex.Escape(label)}\s*:\s*(.*)$", RegexOptions.IgnoreCase);
            if (match.Success)
            {
                var value = match.Groups[1].Value.Trim().Trim('`');
                return value.Length == 0 || Placeholders.Contains(value) ? null : value;
            }
        }

        return null;
    }

    [GeneratedRegex(@"^(#{1,6})\s+(.*?)\s*#*\s*$")]
    private static partial Regex Heading();

    [GeneratedRegex(@"^(steps to reproduce|repro(duction)?( steps)?)$", RegexOptions.IgnoreCase)]
    private static partial Regex Reproduction();
}
