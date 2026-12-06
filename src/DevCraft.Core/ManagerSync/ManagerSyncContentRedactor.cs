using DevCraft.Core.Logging;
using DevCraft.Core.Secrets;

namespace DevCraft.Core.ManagerSync;

/// <summary>
/// Cleans user-written text and URLs before they are synced to Manager (R18, security review finding 3). Feature log
/// content and document contents often hold pasted command output, so URL credentials, token query parameters, bearer
/// and authorization headers, OAuth fields and passwords are masked. Unlike <see cref="ManagerErrorRedactor"/>, folder
/// paths are kept: they are part of what the operator wrote.
/// </summary>
public static class ManagerSyncContentRedactor
{
    public static string? RedactText(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return text;
        }

        text = UrlCredentials.MaskInText(text);
        text = UrlTokenParameters.MaskInText(text);
        return ServiceLogRedactor.Redact(text, []);
    }

    /// <summary>A synced URL without user information or token query parameters.</summary>
    public static string? CleanUrl(string? url) => UrlTokenParameters.Strip(UrlCredentials.StripFromUrl(url));
}
