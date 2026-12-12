using System.Text.RegularExpressions;

namespace DevCraft.Core.Automation;

/// <summary>
/// Where a pull request is on GitHub or GitHub Enterprise, from its URL (WI-145 R13). Null for anything else, so no other
/// address ever reaches <c>gh</c>.
/// </summary>
public sealed partial record PullRequestLocation(string Host, string Owner, string Name, int Number)
{
    public static PullRequestLocation? Parse(string? url) =>
        url is not null && Shape().Match(url.Trim()) is { Success: true } match && int.TryParse(match.Groups["number"].Value, out var number)
            ? new PullRequestLocation(match.Groups["host"].Value, match.Groups["owner"].Value, match.Groups["name"].Value, number)
            : null;

    [GeneratedRegex(@"^https://(?<host>[A-Za-z0-9][A-Za-z0-9.-]*)/(?<owner>[A-Za-z0-9][A-Za-z0-9-_]*)/(?<name>[A-Za-z0-9._][A-Za-z0-9._-]*)/pull/(?<number>[1-9][0-9]{0,8})(?:[/?#][^\s]*)?$")]
    private static partial Regex Shape();
}
