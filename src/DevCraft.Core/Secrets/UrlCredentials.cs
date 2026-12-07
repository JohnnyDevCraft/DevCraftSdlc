using System.Text.RegularExpressions;

namespace DevCraft.Core.Secrets;

/// <summary>
/// Removes the <c>user:password@</c> part of URLs so credentials never leave the machine (R18). Used by the Manager error
/// redactor and the Manager sync mapper for remote, external and pull request URLs.
/// </summary>
public static partial class UrlCredentials
{
    private const string Mask = "***";

    /// <summary>
    /// The URL without its user information, the rest kept byte for byte. URLs with no scheme (for example the scp form
    /// <c>git@github.com:Org/Repo.git</c>) and URLs without user information are returned unchanged.
    /// </summary>
    public static string? StripFromUrl(string? url) =>
        string.IsNullOrEmpty(url) ? url : LeadingUserInfo().Replace(url, m => m.Groups[1].Value, 1);

    /// <summary>Masks the user information of every URL found in free text, for example a git error message.</summary>
    public static string MaskInText(string text) =>
        string.IsNullOrEmpty(text) ? text : UserInfoInText().Replace(text, m => m.Groups[1].Value + Mask + "@");

    [GeneratedRegex(@"^([A-Za-z][A-Za-z0-9+.\-]*://)[^/?#\s@]*@")]
    private static partial Regex LeadingUserInfo();

    /// <summary>
    /// Starts at the literal <c>://</c> and checks the scheme with a lookbehind, so scanning long text (synced documents and
    /// logs) jumps between <c>://</c> occurrences instead of trying a scheme at every letter.
    /// </summary>
    [GeneratedRegex(@"(?<=\b[A-Za-z][A-Za-z0-9+.\-]*)(://)[^/?#\s@'""]+@")]
    private static partial Regex UserInfoInText();
}
