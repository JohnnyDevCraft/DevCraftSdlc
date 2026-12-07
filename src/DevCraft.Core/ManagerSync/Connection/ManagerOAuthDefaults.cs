namespace DevCraft.Core.ManagerSync.Connection;

/// <summary>The fixed values of the Manager sign-in (R4, R10, D3).</summary>
public static class ManagerOAuthDefaults
{
    /// <summary>The loopback port of the sign-in callback; Manager registers exactly this redirect.</summary>
    public const int CallbackPort = 53682;

    public const string CallbackPath = "/callback";

    /// <summary>The one redirect URI, used on the authorize request and again on the token request.</summary>
    public const string RedirectUri = "http://127.0.0.1:53682/callback";

    /// <summary>The only scope requested.</summary>
    public const string Scope = "sync";

    /// <summary>The sync protocol version this client speaks, sent on register.</summary>
    public const string ProtocolVersion = "1";

    /// <summary>Passport's default routes, used with an operator-entered client ID (A13).</summary>
    public const string PassportAuthorizePath = "/oauth/authorize";

    public const string PassportTokenPath = "/oauth/token";

    /// <summary>How long a started sign-in waits for the browser (state and listener).</summary>
    public static readonly TimeSpan SignInLifetime = TimeSpan.FromMinutes(10);

    public const string NotPublishedMessage = "This Manager does not publish its desktop client (WI-129).";

    public static string PortInUseMessage(int port) => $"Port {port} is in use; close the program using it and try again.";
}
