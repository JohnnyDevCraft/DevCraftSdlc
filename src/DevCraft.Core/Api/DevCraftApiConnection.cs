using System.Net.Http.Headers;
using DevCraft.Core.Configuration;
using DevCraft.Core.Mcp;

namespace DevCraft.Core.Api;

/// <summary>
/// The one way DevCraft clients (the CLI and the MCP server) reach the local service: base URL and token file from
/// <c>AppConfig.json</c>, the token read from its file for every call and removed from every message (Beta 12 TASK-004).
/// </summary>
public sealed class DevCraftApiConnection : IDisposable
{
    /// <summary>Calls that wait for the service's tick gate can take two minutes of git work, so never less than this.</summary>
    public static readonly TimeSpan MinimumTimeout = TimeSpan.FromSeconds(150);

    /// <summary>How long a health probe waits: the endpoint never waits for the tick gate, so a slow answer means a hung service.</summary>
    public static readonly TimeSpan DefaultProbeTimeout = TimeSpan.FromSeconds(5);

    private const string Redacted = "[redacted]";

    private readonly HttpClient _http;

    public DevCraftApiConnection(string baseUrl, string tokenFile, HttpMessageHandler? handler = null, TimeSpan? timeout = null, TimeSpan? probeTimeout = null)
    {
        BaseUrl = baseUrl.TrimEnd('/');
        TokenFile = tokenFile;
        ProbeTimeout = probeTimeout ?? DefaultProbeTimeout;
        var effective = timeout is { } t && t > MinimumTimeout ? t : MinimumTimeout;
        _http = new HttpClient(handler ?? new HttpClientHandler(), disposeHandler: handler is null) { Timeout = effective };
    }

    public string BaseUrl { get; }

    public string TokenFile { get; }

    /// <summary>The data folder whose token this connection reads.</summary>
    public string DataFolder => Path.GetDirectoryName(Path.GetFullPath(TokenFile)) ?? "";

    public TimeSpan Timeout => _http.Timeout;

    /// <summary>The timeout for <c>GET /api/health</c> probes.</summary>
    public TimeSpan ProbeTimeout { get; }

    /// <summary>Port and token file from the <c>AppConfig.json</c> the service uses (<c>$DEVCRAFT_APPCONFIG</c>, else beside the binary).</summary>
    public static DevCraftApiConnection FromAppConfig(HttpMessageHandler? handler = null) =>
        From(McpServerOptions.From([], () => AppConfigStore.Load(DataFolders.AppConfigPath())), handler);

    public static DevCraftApiConnection From(McpServerOptions options, HttpMessageHandler? handler = null) =>
        new(options.ApiBaseUrl, options.TokenFile, handler);

    /// <summary>
    /// Sends one request. Never throws for transport problems; they come back as an <see cref="ApiFailure"/>.
    /// <paramref name="timeout"/>, when shorter than <see cref="Timeout"/>, limits this request only.
    /// </summary>
    public async Task<ApiResponse> SendAsync(HttpMethod method, string pathAndQuery, HttpContent? content, bool authorize, CancellationToken cancellationToken, TimeSpan? timeout = null)
    {
        var limit = timeout is { } t && t < _http.Timeout ? t : _http.Timeout;
        string? token = null;
        if (authorize)
        {
            try
            {
                token = (await File.ReadAllTextAsync(TokenFile, cancellationToken)).Trim();
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                return new ApiResponse(null, null, "", ApiFailure.TokenUnreadable, $"Cannot read the DevCraft token file at {TokenFile}: {exception.Message}");
            }
        }

        using var request = new HttpRequestMessage(method, new Uri(BaseUrl + pathAndQuery));
        if (token is { Length: > 0 })
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        request.Content = content;
        using var limited = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        if (limit < _http.Timeout)
        {
            limited.CancelAfter(limit);
        }

        try
        {
            using var response = await _http.SendAsync(request, limited.Token);
            var text = await response.Content.ReadAsStringAsync(limited.Token);
            return new ApiResponse((int)response.StatusCode, response.ReasonPhrase, Redact(text, token));
        }
        catch (HttpRequestException exception) when (SentBeforeFailing(exception))
        {
            return new ApiResponse(null, null, "", ApiFailure.Interrupted,
                Redact($"The DevCraft service at {BaseUrl} stopped answering {method} {StripQuery(pathAndQuery)}: {exception.Message}.", token));
        }
        catch (HttpRequestException exception)
        {
            return new ApiResponse(null, null, "", ApiFailure.Unreachable,
                Redact($"The DevCraft service is not reachable at {BaseUrl}: {exception.Message}. Is it running?", token));
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new ApiResponse(null, null, "", ApiFailure.Timeout,
                $"The DevCraft API did not answer {method} {StripQuery(pathAndQuery)} within {limit.TotalSeconds:0} seconds.");
        }
    }

    /// <summary>Removes the token from any text, so it never reaches the screen, a log or an exception.</summary>
    public static string Redact(string text, string? token) =>
        string.IsNullOrEmpty(token) ? text : text.Replace(token, Redacted, StringComparison.Ordinal);

    /// <summary>Errors that can only happen once the request went out, so the service may have acted on it.</summary>
    private static bool SentBeforeFailing(HttpRequestException exception) =>
        exception.HttpRequestError is HttpRequestError.ResponseEnded or HttpRequestError.InvalidResponse
            or HttpRequestError.HttpProtocolError or HttpRequestError.ConfigurationLimitExceeded;

    private static string StripQuery(string path)
    {
        var index = path.IndexOf('?');
        return index < 0 ? path : path[..index];
    }

    public void Dispose() => _http.Dispose();
}
