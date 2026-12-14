using DevCraft.Core.Secrets;

namespace DevCraft.Core.Git;

/// <summary>
/// The form of a remote URL that may be stored on a Project (WI-151 R5): <c>http</c> and <c>https</c> lose all user
/// information; other schemes lose only a password, so <c>ssh://git@host/...</c> still clones; the scp form is unchanged.
/// </summary>
public static class StoredRemoteUrl
{
    public static string Clean(string url)
    {
        var value = url.Trim();
        var schemeEnd = value.IndexOf("://", StringComparison.Ordinal);
        if (schemeEnd < 0)
        {
            return value;
        }

        var scheme = value[..schemeEnd];
        if (scheme.Equals("http", StringComparison.OrdinalIgnoreCase) || scheme.Equals("https", StringComparison.OrdinalIgnoreCase))
        {
            return UrlCredentials.StripFromUrl(value) ?? value;
        }

        var authorityStart = schemeEnd + 3;
        var authorityEnd = value.IndexOfAny(['/', '?', '#'], authorityStart);
        var authority = authorityEnd < 0 ? value[authorityStart..] : value[authorityStart..authorityEnd];
        var at = authority.LastIndexOf('@');
        var colon = at < 0 ? -1 : authority.IndexOf(':');
        if (colon < 0 || colon > at)
        {
            return value;
        }

        var user = authority[..colon];
        return value[..authorityStart] + user + authority[at..] + (authorityEnd < 0 ? "" : value[authorityEnd..]);
    }

    /// <summary>The URL with any user information masked, for reports and logs.</summary>
    public static string Display(string url) => url.Length == 0 ? "(blank)" : UrlCredentials.MaskInText(url);
}
