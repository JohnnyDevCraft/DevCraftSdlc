using System.Text.RegularExpressions;
using DevCraft.Core.Secrets;

namespace DevCraft.Core.Git;

/// <summary>
/// The form of a remote URL that may be stored on a Project (WI-151 R5): <c>http</c> and <c>https</c> lose all user
/// information; other schemes lose only a password, so <c>ssh://git@host/...</c> still clones; the scp form keeps its user and
/// loses only a password.
/// </summary>
public static partial class StoredRemoteUrl
{
    public static string Clean(string url)
    {
        var value = url.Trim();
        var schemeEnd = value.IndexOf("://", StringComparison.Ordinal);
        if (schemeEnd < 0)
        {
            // The scp form keeps its user (git@) and loses only a password (security review L3).
            return UrlCredentials.StripFromUrl(value) ?? value;
        }

        // Any http flavour (http, https, git+https, ...) loses all user information: a token is often the user name.
        if (value[..schemeEnd].Contains("http", StringComparison.OrdinalIgnoreCase))
        {
            return UrlCredentials.StripFromUrl(value) ?? value;
        }

        return SchemePassword().Replace(value, m => m.Groups[1].Value + m.Groups[2].Value + "@", 1);
    }

    /// <summary>
    /// True when <paramref name="url"/> is a URL (<c>scheme://...</c>) or the scp form (<c>[user@]host:path</c>), the only
    /// shapes a stored remote may take. An origin that starts with <c>-</c>, uses <c>ext::</c>, or is a local path is not,
    /// so it is never stored and later handed to <c>git clone</c> (security review L1).
    /// </summary>
    public static bool IsRepositoryAddress(string url)
    {
        var value = url.Trim();
        return value.Length > 0 && !value.StartsWith('-') && (SchemeUrl().IsMatch(value) || ScpForm().IsMatch(value));
    }

    /// <summary>The URL with any user information masked, for reports and logs.</summary>
    public static string Display(string url) => url.Length == 0 ? "(blank)" : UrlCredentials.MaskInText(UrlCredentials.MaskUrl(url));

    /// <summary>A non-http scheme's <c>user:password@</c>; the password may contain <c>/</c> but is not a port and a path.</summary>
    [GeneratedRegex(@"^([A-Za-z][A-Za-z0-9+.\-]*://)([^/?#\s@:]*):(?!\d+(?:[/?#]|$))[^?#\s@]*@")]
    private static partial Regex SchemePassword();

    [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9+.\-]*://[^\s/?#]+\S*$")]
    private static partial Regex SchemeUrl();

    /// <summary><c>[user@]host:path</c> with a host of at least two characters, so a Windows drive letter is not a host.</summary>
    [GeneratedRegex(@"^(?:[^@/\s:]+@)?[A-Za-z0-9][A-Za-z0-9.\-]+:(?!:)[^\s]+$")]
    private static partial Regex ScpForm();
}
