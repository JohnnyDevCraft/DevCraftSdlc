using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DevCraft.Core.Logging;
using Microsoft.Extensions.Logging;

namespace DevCraft.Core.ManagerSync.Api;

/// <summary>
/// <see cref="IManagerSyncApi"/> over the named <see cref="ManagerSyncHttpClient.Name"/> client. Every call has its own
/// time limit (<see cref="ManagerSyncTimeouts"/>); a timeout, network failure or unreadable success body is a
/// <see cref="ManagerSyncErrorKind.ServerFailure"/> with a fixed message, never the exception text.
/// </summary>
public sealed class ManagerSyncApi(Func<HttpClient> client, ManagerSyncTimeouts? timeouts = null, IServiceActivityLog? log = null) : IManagerSyncApi
{
    private readonly ManagerSyncTimeouts _timeouts = timeouts ?? ManagerSyncTimeouts.Default;

    public Task<ManagerSyncResult<ManagerSyncDiscovery>> GetDiscoveryAsync(Uri origin, CancellationToken cancellationToken = default) =>
        SendAsync(() => ManagerSyncRequestBuilder.Anonymous(HttpMethod.Get, origin, "/api/v1/oauth/desktop-client"),
            ReadPlain<ManagerSyncDiscovery>, token: false, cancellationToken);

    public Task<ManagerSyncResult<ManagerSyncTokenResponse>> ExchangeCodeAsync(ManagerSyncCodeExchange request, CancellationToken cancellationToken = default) =>
        SendAsync(() => ManagerSyncRequestBuilder.Token(request.TokenUrl,
            [
                new("grant_type", "authorization_code"),
                new("client_id", request.ClientId),
                new("redirect_uri", request.RedirectUri),
                new("code_verifier", request.CodeVerifier),
                new("code", request.Code),
            ]),
            ReadPlain<ManagerSyncTokenResponse>, token: true, cancellationToken);

    public Task<ManagerSyncResult<ManagerSyncTokenResponse>> RefreshTokenAsync(ManagerSyncTokenRefresh request, CancellationToken cancellationToken = default) =>
        SendAsync(() => ManagerSyncRequestBuilder.Token(request.TokenUrl,
            [
                new("grant_type", "refresh_token"),
                new("refresh_token", request.RefreshToken),
                new("client_id", request.ClientId),
                new("scope", request.Scope),
            ]),
            ReadPlain<ManagerSyncTokenResponse>, token: true, cancellationToken);

    public Task<ManagerSyncResult<ManagerSyncInstallation>> RegisterAsync(ManagerSyncCallContext context, ManagerSyncRegistration registration, CancellationToken cancellationToken = default) =>
        SendAsync(() => ManagerSyncRequestBuilder.Api(HttpMethod.Post, context, "/api/v1/installations/register", registration, sendInstallationKey: false),
            ReadData<ManagerSyncInstallation>, token: false, cancellationToken);

    public Task<ManagerSyncResult<ManagerSyncInstallation>> GetCurrentInstallationAsync(ManagerSyncCallContext context, CancellationToken cancellationToken = default) =>
        SendAsync(() => ManagerSyncRequestBuilder.Api(HttpMethod.Get, context, "/api/v1/installations/current"),
            ReadData<ManagerSyncInstallation>, token: false, cancellationToken);

    public Task<ManagerSyncResult<ManagerSyncHeartbeatResult>> HeartbeatAsync(ManagerSyncCallContext context, ManagerSyncHeartbeat heartbeat, CancellationToken cancellationToken = default) =>
        SendAsync(() => ManagerSyncRequestBuilder.Api(HttpMethod.Post, context, "/api/v1/installations/heartbeat", heartbeat),
            ReadPlain<ManagerSyncHeartbeatResult>, token: false, cancellationToken);

    public Task<ManagerSyncResult<ManagerSyncMessage>> DisconnectAsync(ManagerSyncCallContext context, CancellationToken cancellationToken = default) =>
        SendAsync(() => ManagerSyncRequestBuilder.Api(HttpMethod.Post, context, "/api/v1/installations/disconnect"),
            ReadPlain<ManagerSyncMessage>, token: false, cancellationToken);

    public Task<ManagerSyncResult<IReadOnlyList<ManagerSyncCursor>>> GetCursorsAsync(ManagerSyncCallContext context, CancellationToken cancellationToken = default) =>
        SendAsync(() => ManagerSyncRequestBuilder.Api(HttpMethod.Get, context, "/api/v1/sync/cursors"),
            ReadData<IReadOnlyList<ManagerSyncCursor>>, token: false, cancellationToken);

    public Task<ManagerSyncResult<ManagerSyncInventoryPage>> GetInventoryAsync(ManagerSyncCallContext context, string entityType, string? cursor, CancellationToken cancellationToken = default)
    {
        var query = $"entity_type={Uri.EscapeDataString(entityType)}" + (cursor is null ? "" : $"&cursor={Uri.EscapeDataString(cursor)}");
        return SendAsync(() => ManagerSyncRequestBuilder.Api(HttpMethod.Get, context, "/api/v1/sync/inventory?" + query),
            ManagerSyncInventoryPage.Read, token: false, cancellationToken);
    }

    public Task<ManagerSyncResult<ManagerSyncSession>> CreateSessionAsync(ManagerSyncCallContext context, ManagerSyncSessionRequest request, CancellationToken cancellationToken = default) =>
        SendAsync(() => ManagerSyncRequestBuilder.Api(HttpMethod.Post, context, "/api/v1/sync/sessions", request),
            ReadData<ManagerSyncSession>, token: false, cancellationToken);

    public Task<ManagerSyncResult<ManagerSyncBatchResult>> PutBatchAsync(ManagerSyncCallContext context, Guid sessionId, int batchNumber, ManagerSyncBatch batch, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(batchNumber);
        var body = BatchBody(batch);
        return SendAsync(() =>
            {
                var request = ManagerSyncRequestBuilder.Api(HttpMethod.Put, context, $"/api/v1/sync/sessions/{sessionId:D}/batches/{batchNumber}");
                request.Content = ManagerSyncRequestBuilder.Json(body);
                return request;
            },
            ReadPlain<ManagerSyncBatchResult>, token: false, cancellationToken);
    }

    public Task<ManagerSyncResult<ManagerSyncSession>> CompleteSessionAsync(ManagerSyncCallContext context, Guid sessionId, ManagerSyncSessionCompletion completion, CancellationToken cancellationToken = default)
    {
        if (completion.Status is not (ManagerSyncSessionStatus.Completed or ManagerSyncSessionStatus.Partial or ManagerSyncSessionStatus.Failed))
        {
            throw new ArgumentException("A session can only be completed as Completed, Partial or Failed.", nameof(completion));
        }

        return SendAsync(() => ManagerSyncRequestBuilder.Api(HttpMethod.Post, context, $"/api/v1/sync/sessions/{sessionId:D}/complete", completion),
            ReadData<ManagerSyncSession>, token: false, cancellationToken);
    }

    public Task<ManagerSyncResult<IReadOnlyList<ManagerSyncDirective>>> GetPendingDirectivesAsync(ManagerSyncCallContext context, CancellationToken cancellationToken = default) =>
        SendAsync(() => ManagerSyncRequestBuilder.Api(HttpMethod.Get, context, "/api/v1/directives/pending"),
            ReadData<IReadOnlyList<ManagerSyncDirective>>, token: false, cancellationToken);

    public Task<ManagerSyncResult<ManagerSyncDirective>> AcknowledgeDirectiveAsync(ManagerSyncCallContext context, Guid directiveId, CancellationToken cancellationToken = default) =>
        SendAsync(() => ManagerSyncRequestBuilder.Api(HttpMethod.Post, context, $"/api/v1/directives/{directiveId:D}/acknowledge"),
            ReadData<ManagerSyncDirective>, token: false, cancellationToken);

    public Task<ManagerSyncResult<ManagerSyncDirectiveEventResult>> SendDirectiveEventAsync(ManagerSyncCallContext context, Guid directiveId, ManagerSyncDirectiveEvent directiveEvent, CancellationToken cancellationToken = default) =>
        SendAsync(() => ManagerSyncRequestBuilder.Api(HttpMethod.Post, context, $"/api/v1/directives/{directiveId:D}/events", directiveEvent),
            ReadPlain<ManagerSyncDirectiveEventResult>, token: false, cancellationToken);

    /// <summary>
    /// <c>{entity_type, payload_hash, records}</c> with the hash taken over the exact <c>records</c> bytes sent, written
    /// raw so serialization cannot drift between hashing and sending.
    /// </summary>
    private static string BatchBody(ManagerSyncBatch batch)
    {
        var records = JsonSerializer.Serialize(batch.Records, ManagerSyncJson.Options);
        var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(records)));
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteString("entity_type", batch.EntityType);
            writer.WriteString("payload_hash", hash);
            writer.WritePropertyName("records");
            writer.WriteRawValue(records, skipInputValidation: true);
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static T? ReadPlain<T>(string body) => JsonSerializer.Deserialize<T>(body, ManagerSyncJson.Options);

    private static T? ReadData<T>(string body) => JsonSerializer.Deserialize<ManagerSyncDataEnvelope<T>>(body, ManagerSyncJson.Options) is { } envelope
        ? envelope.Data
        : default;

    /// <summary>
    /// Sends one request and logs a failure as one Warning with the method, path, kind and status only: never headers,
    /// bodies or exception text, so no token, code or verifier can reach the service log (R15).
    /// </summary>
    private async Task<ManagerSyncResult<T>> SendAsync<T>(Func<HttpRequestMessage> build, Func<string, T?> read, bool token, CancellationToken cancellationToken)
    {
        using var request = build();
        var result = await SendAsync(request, read, token, cancellationToken);
        if (result.Error is { } error && log is not null)
        {
            log.Log(LogLevel.Warning, "Manager", token ? "token" : "api",
                $"{request.Method} {request.RequestUri!.AbsolutePath} failed: {error.Kind}{(error.HttpStatus is { } status ? $" (HTTP {status})" : "")}");
        }

        return result;
    }

    private async Task<ManagerSyncResult<T>> SendAsync<T>(HttpRequestMessage request, Func<string, T?> read, bool token, CancellationToken cancellationToken)
    {
        var limit = token ? _timeouts.Token : _timeouts.Api;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(limit);

        int status;
        string body;
        try
        {
            using var response = await client().SendAsync(request, timeout.Token);
            status = (int)response.StatusCode;
            body = await response.Content.ReadAsStringAsync(timeout.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return ManagerSyncResult<T>.Failure(new(ManagerSyncErrorKind.ServerFailure, null,
                $"Manager did not answer within {limit.TotalSeconds:0.##} seconds."));
        }
        catch (HttpRequestException)
        {
            return ManagerSyncResult<T>.Failure(new(ManagerSyncErrorKind.ServerFailure, null, "Manager could not be reached."));
        }

        if (status is < 200 or > 299)
        {
            return ManagerSyncResult<T>.Failure(token
                ? ManagerSyncErrorClassifier.ClassifyToken(status, body)
                : ManagerSyncErrorClassifier.Classify(status, body));
        }

        try
        {
            if (read(body) is { } value)
            {
                return ManagerSyncResult<T>.Success(value, status);
            }
        }
        catch (JsonException)
        {
        }

        return ManagerSyncResult<T>.Failure(new(ManagerSyncErrorKind.ServerFailure, status, "Manager returned a response this client cannot read."));
    }
}
