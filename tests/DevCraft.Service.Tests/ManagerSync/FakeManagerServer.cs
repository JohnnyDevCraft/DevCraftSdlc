using System.Net;
using System.Text;
using DevCraft.Core.ManagerSync;

namespace DevCraft.Service.Tests.ManagerSync;

/// <summary>
/// A scripted DevCraft Manager on the default origin, as the primary handler of the service's "manager" client: answers
/// discovery, the token endpoint (code and refresh grants, rotating tokens), register, current and disconnect. Nothing
/// leaves the machine. <see cref="Down"/> answers 503 everywhere.
/// </summary>
public sealed class FakeManagerServer : HttpMessageHandler
{
    public const string ClientId = "desktop-client-0001";
    public const string Code = "fake-auth-code-7f3a9c";

    private readonly List<(HttpMethod Method, string Path, string? Body, string? Authorization)> _requests = [];
    private int _tokenCount;

    public bool Down { get; set; }

    public bool DisconnectDown { get; set; }

    /// <summary>When set, <c>installations/disconnect</c> waits for it (or the request's cancellation) before answering.</summary>
    public TaskCompletionSource? HoldDisconnect { get; set; }

    public bool RemoteDirectivesEnabled { get; set; } = true;

    public IReadOnlyList<(HttpMethod Method, string Path, string? Body, string? Authorization)> Requests
    {
        get
        {
            lock (_requests)
            {
                return [.. _requests];
            }
        }
    }

    /// <summary>Every access and refresh token handed out so far.</summary>
    public List<string> IssuedTokens { get; } = [];

    public static string AccessToken(int n) => $"fake-access-token-{n}-0123456789abcdef";

    public static string RefreshToken(int n) => $"fake-refresh-token-{n}-fedcba9876543210";

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        var path = request.RequestUri!.AbsolutePath;
        lock (_requests)
        {
            _requests.Add((request.Method, path, body, request.Headers.Authorization?.ToString()));
        }

        if (Down || !request.RequestUri.AbsoluteUri.StartsWith(ManagerSyncDefaults.DefaultOrigin + "/", StringComparison.Ordinal))
        {
            return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
        }

        if (path == "/api/v1/installations/disconnect" && HoldDisconnect is { } hold)
        {
            await hold.Task.WaitAsync(cancellationToken);
        }

        return (request.Method.Method, path) switch
        {
            ("GET", "/api/v1/oauth/desktop-client") => Json(HttpStatusCode.OK, Discovery()),
            ("POST", "/oauth/token") => Json(HttpStatusCode.OK, Tokens()),
            ("POST", "/api/v1/installations/register") => Json(HttpStatusCode.Created, Installation(body)),
            ("GET", "/api/v1/installations/current") => Json(HttpStatusCode.OK, Installation(null)),
            ("POST", "/api/v1/installations/disconnect") => DisconnectDown
                ? new HttpResponseMessage(HttpStatusCode.BadGateway)
                : Json(HttpStatusCode.OK, """{"message":"Installation disconnected."}"""),
            _ => new HttpResponseMessage(HttpStatusCode.NotFound),
        };
    }

    private static string Discovery() =>
        $$"""
          {"client_id":"{{ClientId}}","authorize_url":"{{ManagerSyncDefaults.DefaultOrigin}}/oauth/authorize",
           "token_url":"{{ManagerSyncDefaults.DefaultOrigin}}/oauth/token","redirect_uri":"http://127.0.0.1:53682/callback",
           "scopes":["sync"],"pkce":"S256","protocol_version":"1","capabilities":["safe-full-sync"]}
          """;

    private string Tokens()
    {
        var n = Interlocked.Increment(ref _tokenCount);
        lock (IssuedTokens)
        {
            IssuedTokens.Add(AccessToken(n));
            IssuedTokens.Add(RefreshToken(n));
        }

        return $$"""{"token_type":"Bearer","expires_in":43200,"access_token":"{{AccessToken(n)}}","refresh_token":"{{RefreshToken(n)}}"}""";
    }

    private string Installation(string? registerBody)
    {
        var key = registerBody is null
            ? "00000000-0000-0000-0000-000000000000"
            : System.Text.Json.Nodes.JsonNode.Parse(registerBody)!["installation_key"]!.GetValue<string>();
        return $$"""
                 {"data":{"id":"5d1b7c2e-0d7e-4a51-9d4f-8f0c2a7c1b11","installation_key":"{{key}}","name":"Test Mac","hostname":"test-mac",
                  "description":null,"operating_system":"macOS","devcraft_version":"2.0.0","service_version":"2.0.0","source_schema_version":10,
                  "protocol_version":"1","sync_interval_seconds":60,"status":"Online","is_enabled":true,
                  "remote_directives_enabled":{{(RemoteDirectivesEnabled ? "true" : "false")}},"registered_at":"2026-12-05T12:00:00Z",
                  "last_heartbeat_at":null,"last_successful_sync_at":null} }
                 """;
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
}
