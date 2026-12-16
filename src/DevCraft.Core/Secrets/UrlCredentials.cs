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
    /// <remarks>
    /// Also removed: a password that contains <c>/</c> (<c>ssh://user:pa/ss@host</c>), and the password of the scp form
    /// (<c>user:token@host:path</c> becomes <c>user@host:path</c>). A port followed by a path that contains <c>@</c>
    /// (<c>https://host:443/o/r@v1</c>) is not user information and is left alone (security review L3).
    /// </remarks>
    public static string? StripFromUrl(string? url) =>
        string.IsNullOrEmpty(url) ? url : ScpPassword().Replace(LeadingUserInfo().Replace(url, m => m.Groups[1].Value, 1), m => m.Groups[1].Value + "@", 1);

    /// <summary>
    /// One URL with its user information masked: every scheme's user information, and the password of the scp form. For a
    /// single URL shown in a report or log; free text uses <see cref="MaskInText"/>.
    /// </summary>
    public static string MaskUrl(string url) =>
        string.IsNullOrEmpty(url)
            ? url
            : ScpPassword().Replace(LeadingUserInfo().Replace(url, m => m.Groups[1].Value + Mask + "@", 1), m => m.Groups[1].Value + ":" + Mask + "@", 1);

    /// <summary>Masks the user information of every URL found in free text, for example a git error message.</summary>
    public static string MaskInText(string text) =>
        string.IsNullOrEmpty(text) ? text : UserInfoInText().Replace(text, m => m.Groups[1].Value + Mask + "@");

    /// <summary>
    /// The user information after the scheme: either with no <c>/</c>, or a user, a colon and a password that may contain
    /// <c>/</c> but does not start with a port number followed by a path.
    /// </summary>
    [GeneratedRegex(@"^([A-Za-z][A-Za-z0-9+.\-]*://)(?:[^/?#\s@]*|[^/?#\s@:]*:(?!\d+(?:[/?#]|$))[^?#\s@]*)@")]
    private static partial Regex LeadingUserInfo();

    /// <summary>The scp form with a password: <c>user:password@host:path</c>.</summary>
    [GeneratedRegex(@"^([^@/\s:]+):[^@/\s]+@(?=[^@/\s:]+:)")]
    private static partial Regex ScpPassword();

    /// <summary>
    /// Starts at the literal <c>://</c> and checks the scheme with a lookbehind, so scanning long text (synced documents and
    /// logs) jumps between <c>://</c> occurrences instead of trying a scheme at every letter.
    /// </summary>
    [GeneratedRegex(@"(?<=\b[A-Za-z][A-Za-z0-9+.\-]*)(://)[^/?#\s@'""]+@")]
    private static partial Regex UserInfoInText();
}
