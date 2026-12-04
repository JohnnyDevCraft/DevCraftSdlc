using System.Text.RegularExpressions;

namespace DevCraft.Cli.Settings;

/// <summary>
/// Hides the password part of a database connection string on screen (R8.2) and puts the stored password back when
/// the operator leaves the mask in place, so the stored value is sent unchanged unless edited.
/// </summary>
public static partial class ConnectionStringMask
{
    public const string Mask = "********";

    // A quoted value may contain ';' (doubled quotes escape a quote), so it is matched whole before the plain form.
    [GeneratedRegex(@"(?<key>(?:^|;)\s*(?:password|pwd)\s*=)(?<value>\s*""(?:[^""]|"""")*""\s*|\s*'(?:[^']|'')*'\s*|[^;]*)", RegexOptions.IgnoreCase)]
    private static partial Regex PasswordPart();

    /// <summary>The connection string with every password value replaced by <see cref="Mask"/>.</summary>
    public static string Apply(string connectionString) =>
        PasswordPart().Replace(connectionString, match => match.Value.Length == match.Groups["key"].Length
            ? match.Value
            : match.Groups["key"].Value + Mask);

    /// <summary>The edited text with each masked password replaced by the stored password.</summary>
    public static string Restore(string edited, string stored)
    {
        string? password = PasswordPart().Match(stored) is { Success: true } match ? match.Groups["value"].Value : null;
        if (password is null)
        {
            return edited;
        }

        return PasswordPart().Replace(edited, part => part.Groups["value"].Value.Trim() == Mask
            ? part.Groups["key"].Value + password
            : part.Value);
    }
}
