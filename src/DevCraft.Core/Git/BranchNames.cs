using System.Text.RegularExpressions;

namespace DevCraft.Core.Git;

/// <summary>
/// The branch names DevCraft accepts from an agent (PR #16 security review 1). Git allows <c>$ ( ) ; | &amp;</c> and
/// backticks in a ref name, and a branch name reaches prompts other agents follow, so only a conservative set is stored:
/// letters, digits, <c>.</c>, <c>_</c>, <c>/</c> and <c>-</c>, not starting with <c>-</c> or <c>/</c>, with no <c>..</c>,
/// <c>//</c>, <c>/.</c>, and not ending with <c>/</c>, <c>.</c> or <c>.lock</c>.
/// </summary>
public static partial class BranchNames
{
    public const string Rule =
        "A branch name may use only letters, digits, '.', '_', '/' and '-'; it may not start with '-' or '/', contain '..', '//' or '/.', or end with '/', '.' or '.lock'.";

    public static bool IsSafe(string? name) =>
        !string.IsNullOrEmpty(name)
        && name.Length <= 255
        && Allowed().IsMatch(name)
        && name[0] is not ('-' or '/' or '.')
        && !name.Contains("..", StringComparison.Ordinal)
        && !name.Contains("//", StringComparison.Ordinal)
        && !name.Contains("/.", StringComparison.Ordinal)
        && !name.EndsWith('/') && !name.EndsWith('.')
        && !name.EndsWith(".lock", StringComparison.Ordinal);

    [GeneratedRegex("^[A-Za-z0-9._/-]+$")]
    private static partial Regex Allowed();
}
