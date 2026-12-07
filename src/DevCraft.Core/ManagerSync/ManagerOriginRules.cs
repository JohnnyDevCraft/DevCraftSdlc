using DevCraft.Core.Data;

namespace DevCraft.Core.ManagerSync;

/// <summary>
/// The one rule for a DevCraft Manager origin (R2), used for the settings URL and, in Phase 7, the discovery document's
/// URLs: absolute HTTPS, no credentials, query or fragment, no trailing slash, at most 512 characters. Plain HTTP to
/// <c>127.0.0.1</c> or <c>localhost</c> is accepted only while <see cref="AllowLoopbackHttpVariable"/> is <c>1</c>, so
/// integration tests can talk to a local Manager; it never applies to any other host.
/// </summary>
public static class ManagerOriginRules
{
    /// <summary>
    /// Test seam, not a product setting (a documented exception to R2's HTTPS-only rule). Set to exactly <c>1</c> in the
    /// service's environment only by <c>tools/manager-integration.sh</c> and the tests, to reach a Manager running on
    /// this machine over plain HTTP. It relaxes nothing for any other host: HTTPS is still required everywhere else, and
    /// the discovery URLs must still sit on the configured origin. It is kept in Release builds on purpose: CI runs the
    /// test suite in Release, and the variable can only be set by someone who already controls the service's
    /// environment. Operators should never set it.
    /// </summary>
    public const string AllowLoopbackHttpVariable = "DEVCRAFT_MANAGER_ALLOW_LOOPBACK_HTTP";

    public const int MaxLength = DevCraftDbContext.OriginMaxLength;

    /// <summary>The loopback switch as set in the environment of this process; off unless the variable is exactly <c>1</c>.</summary>
    public static ManagerLoopbackHttp LoopbackHttpFromEnvironment() =>
        Environment.GetEnvironmentVariable(AllowLoopbackHttpVariable) == "1" ? ManagerLoopbackHttp.Allowed : ManagerLoopbackHttp.Refused;

    /// <summary>Checks <paramref name="value"/> with the loopback switch read from the environment.</summary>
    public static ManagerOriginCheck Normalize(string? value) => Normalize(value, LoopbackHttpFromEnvironment());

    public static ManagerOriginCheck Normalize(string? value, ManagerLoopbackHttp loopbackHttp)
    {
        var text = value?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            return Refuse("Enter the Manager URL.");
        }

        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri) || uri.IsFile || uri.IsUnc || string.IsNullOrEmpty(uri.Host))
        {
            return Refuse("The Manager URL must be an absolute https:// URL.");
        }

        if (uri.Scheme != Uri.UriSchemeHttps && !(loopbackHttp == ManagerLoopbackHttp.Allowed && IsLoopbackHttp(uri)))
        {
            return Refuse("The Manager URL must use https://.");
        }

        if (uri.UserInfo.Length > 0)
        {
            return Refuse("The Manager URL must not contain a user name or password.");
        }

        if (uri.Query.Length > 0 || uri.Fragment.Length > 0 || text.Contains('?') || text.Contains('#'))
        {
            return Refuse("The Manager URL must not contain a query or fragment.");
        }

        var origin = uri.GetLeftPart(UriPartial.Path).TrimEnd('/');
        return origin.Length > MaxLength
            ? Refuse($"The Manager URL must be at most {MaxLength} characters.")
            : new ManagerOriginCheck(origin, null);
    }

    private static bool IsLoopbackHttp(Uri uri) =>
        uri.Scheme == Uri.UriSchemeHttp && (uri.Host == "127.0.0.1" || uri.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase));

    private static ManagerOriginCheck Refuse(string error) => new(null, error);
}
