using System.Text.RegularExpressions;

namespace DevCraft.Core.Secrets;

/// <summary>
/// Removes query parameters that carry credentials (<c>access_token</c>, <c>private_token</c>, <c>token</c>,
/// <c>sig</c>) so they never leave the machine (R18). <see cref="UrlCredentials"/> handles <c>user:password@</c>; this
/// handles the query string. Used by the Manager sync mapper for synced URLs and free text.
/// </summary>
public static partial class UrlTokenParameters
{
    private const string Mask = "***";

    /// <summary>
    /// The URL without token parameters, everything else kept byte for byte; the <c>?</c> goes too when no parameter is
    /// left. URLs without a query string are returned unchanged.
    /// </summary>
    public static string? Strip(string? url)
    {
        if (string.IsNullOrEmpty(url))
        {
            return url;
        }

        var queryStart = url.IndexOf('?');
        if (queryStart < 0)
        {
            return url;
        }

        var fragmentStart = url.IndexOf('#', queryStart);
        var queryEnd = fragmentStart < 0 ? url.Length : fragmentStart;
        var parameters = url[(queryStart + 1)..queryEnd].Split('&');
        var kept = parameters.Where(p => !IsTokenParameter(p)).ToArray();
        if (kept.Length == parameters.Length)
        {
            return url;
        }

        var query = kept.Length == 0 ? "" : "?" + string.Join('&', kept);
        return url[..queryStart] + query + url[queryEnd..];
    }

    /// <summary>Masks the value of every token parameter found in a URL query inside free text.</summary>
    public static string MaskInText(string text) =>
        string.IsNullOrEmpty(text) ? text : TokenParameterInText().Replace(text, m => m.Groups[1].Value + Mask);

    private static bool IsTokenParameter(string parameter)
    {
        var name = parameter.Split('=', 2)[0];
        return TokenParameterName().IsMatch(name);
    }

    [GeneratedRegex(@"^(?i:access_token|private_token|token|sig)$")]
    private static partial Regex TokenParameterName();

    [GeneratedRegex(@"(?i)([?&](?:access_token|private_token|token|sig)=)(?!\*\*\*)[^&\s#""'<>]+")]
    private static partial Regex TokenParameterInText();
}
