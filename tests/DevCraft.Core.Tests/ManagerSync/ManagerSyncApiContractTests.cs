using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using DevCraft.Core.ManagerSync.Api;
using static DevCraft.Core.Tests.ManagerSync.ManagerSyncWireSamples;

namespace DevCraft.Core.Tests.ManagerSync;

/// <summary>The Manager client against the wire contract read from Manager's code (Research T1), using a fake handler.</summary>
public sealed class ManagerSyncApiContractTests
{
    private static readonly ManagerSyncCallContext Context = new(Origin, AccessToken, InstallationKey);

    private sealed record WireCase(
        Func<IManagerSyncApi, Task<bool>> Call,
        HttpStatusCode ResponseStatus,
        string ResponseBody,
        string Method,
        string Path,
        bool Bearer,
        bool InstallationHeader,
        string? ContentType,
        string? JsonBody = null,
        IReadOnlyDictionary<string, string>? FormBody = null);

    private static readonly Dictionary<string, WireCase> WireCases = new()
    {
        ["discovery"] = new(
            async api => (await api.GetDiscoveryAsync(Origin)).Succeeded,
            HttpStatusCode.OK, DiscoveryDocument, "GET", "/api/v1/oauth/desktop-client", Bearer: false, InstallationHeader: false, ContentType: null),
        ["token-authorization-code"] = new(
            async api => (await api.ExchangeCodeAsync(new ManagerSyncCodeExchange(TokenUrl, ClientId, AuthorizationCode, CodeVerifier, RedirectUri))).Succeeded,
            HttpStatusCode.OK, TokenResponse, "POST", "/oauth/token", Bearer: false, InstallationHeader: false, "application/x-www-form-urlencoded",
            FormBody: new Dictionary<string, string>
            {
                ["grant_type"] = "authorization_code", ["client_id"] = ClientId, ["redirect_uri"] = RedirectUri,
                ["code_verifier"] = CodeVerifier, ["code"] = AuthorizationCode,
            }),
        ["token-refresh"] = new(
            async api => (await api.RefreshTokenAsync(new ManagerSyncTokenRefresh(TokenUrl, ClientId, RefreshToken))).Succeeded,
            HttpStatusCode.OK, TokenResponse, "POST", "/oauth/token", Bearer: false, InstallationHeader: false, "application/x-www-form-urlencoded",
            FormBody: new Dictionary<string, string>
            {
                ["grant_type"] = "refresh_token", ["refresh_token"] = RefreshToken, ["client_id"] = ClientId, ["scope"] = "sync",
            }),
        ["register"] = new(
            async api => (await api.RegisterAsync(Context, new ManagerSyncRegistration(
                InstallationKey, "Mac", "mac.local", SyncIntervalSeconds: 60, Description: "Work laptop", OperatingSystem: "macOS 27",
                DevCraftVersion: "2.0.0-beta.13", ServiceVersion: "2.0.0-beta.13", SourceSchemaVersion: 10, ProtocolVersion: "1"))).Succeeded,
            HttpStatusCode.Created, $$"""{"data":{{InstallationResource}}}""", "POST", "/api/v1/installations/register", Bearer: true, InstallationHeader: false, "application/json",
            JsonBody: """
                {"installation_key":"8f14e45f-ceea-467f-a0e6-5b9a1d2c3b4a","name":"Mac","hostname":"mac.local","description":"Work laptop",
                 "operating_system":"macOS 27","devcraft_version":"2.0.0-beta.13","service_version":"2.0.0-beta.13",
                 "source_schema_version":10,"protocol_version":"1","sync_interval_seconds":60}
                """),
        ["register-minimal-still-sends-interval"] = new(
            async api => (await api.RegisterAsync(Context, new ManagerSyncRegistration(InstallationKey, "Mac", "mac.local", SyncIntervalSeconds: 900))).Succeeded,
            HttpStatusCode.OK, $$"""{"data":{{InstallationResource}}}""", "POST", "/api/v1/installations/register", Bearer: true, InstallationHeader: false, "application/json",
            JsonBody: """{"installation_key":"8f14e45f-ceea-467f-a0e6-5b9a1d2c3b4a","name":"Mac","hostname":"mac.local","sync_interval_seconds":900}"""),
        ["current"] = new(
            async api => (await api.GetCurrentInstallationAsync(Context)).Succeeded,
            HttpStatusCode.OK, $$"""{"data":{{InstallationResource}}}""", "GET", "/api/v1/installations/current", Bearer: true, InstallationHeader: true, ContentType: null),
        ["heartbeat"] = new(
            async api => (await api.HeartbeatAsync(Context, new ManagerSyncHeartbeat(SyncIntervalSeconds: 60, ActiveWorkCount: 2, ActiveAgentCount: 1,
                DevCraftVersion: "2.0.0-beta.13", ServiceVersion: "2.0.0-beta.13", SourceSchemaVersion: 10, ProtocolVersion: "1"))).Succeeded,
            HttpStatusCode.OK, """{"status":"Online","pending_directives":2,"server_time":"2026-12-05T10:00:00+00:00"}""",
            "POST", "/api/v1/installations/heartbeat", Bearer: true, InstallationHeader: true, "application/json",
            JsonBody: """
                {"active_work_count":2,"active_agent_count":1,"devcraft_version":"2.0.0-beta.13","service_version":"2.0.0-beta.13",
                 "source_schema_version":10,"protocol_version":"1","sync_interval_seconds":60}
                """),
        ["disconnect"] = new(
            async api => (await api.DisconnectAsync(Context)).Succeeded,
            HttpStatusCode.OK, """{"message":"Installation disconnected."}""", "POST", "/api/v1/installations/disconnect", Bearer: true, InstallationHeader: true, ContentType: null),
        ["cursors"] = new(
            async api => (await api.GetCursorsAsync(Context)).Succeeded,
            HttpStatusCode.OK, """{"data":[{"entity_type":"projects","source_epoch":"c0ffee00-1234-4abc-9def-00112233aabb","last_applied_revision":7,"last_full_sync_at":null,"last_incremental_sync_at":"2026-12-05T10:00:00+00:00"}]}""",
            "GET", "/api/v1/sync/cursors", Bearer: true, InstallationHeader: true, ContentType: null),
        ["create-session"] = new(
            async api => (await api.CreateSessionAsync(Context, new ManagerSyncSessionRequest(ClientRequestId, ManagerSyncType.Incremental, Epoch))).Succeeded,
            HttpStatusCode.Created, $$"""{"data":{{SessionResource}}}""", "POST", "/api/v1/sync/sessions", Bearer: true, InstallationHeader: true, "application/json",
            JsonBody: """{"client_request_id":"a1b2c3d4-e5f6-4a7b-8c9d-0e1f2a3b4c5d","sync_type":"Incremental","source_epoch":"c0ffee00-1234-4abc-9def-00112233aabb"}"""),
        ["put-batch"] = new(
            async api => (await api.PutBatchAsync(Context, SessionId, 3, new ManagerSyncBatch("projects",
            [
                new ManagerSyncWireRecord(RecordId, 7, Deleted: false, DeletedAt: null, Data: new JsonObject { ["name"] = "Alpha" }),
                new ManagerSyncWireRecord(EventId, 8, Deleted: true, DeletedAt: LocalTime, Data: null),
            ]))).Succeeded,
            HttpStatusCode.OK, BatchResponse("Processed"), "PUT", "/api/v1/sync/sessions/0d6b1c9e-2f3a-4b5c-8d7e-9f0a1b2c3d4e/batches/3",
            Bearer: true, InstallationHeader: true, "application/json",
            JsonBody: """
                {"entity_type":"projects","payload_hash":"<hash>","records":[
                 {"source_id":"abcdef01-2345-4678-9abc-def012345678","source_revision":7,"deleted":false,"data":{"name":"Alpha"}},
                 {"source_id":"facade00-0000-4000-8000-000000000002","source_revision":8,"deleted":true,"deleted_at":"2026-12-05T10:30:45Z"}]}
                """),
        ["complete-session"] = new(
            async api => (await api.CompleteSessionAsync(Context, SessionId, new ManagerSyncSessionCompletion(ManagerSyncSessionStatus.Partial, "2 records held"))).Succeeded,
            HttpStatusCode.OK, $$"""{"data":{{SessionResource}}}""", "POST", "/api/v1/sync/sessions/0d6b1c9e-2f3a-4b5c-8d7e-9f0a1b2c3d4e/complete",
            Bearer: true, InstallationHeader: true, "application/json",
            JsonBody: """{"status":"Partial","error_message":"2 records held"}"""),
        ["pending-directives"] = new(
            async api => (await api.GetPendingDirectivesAsync(Context)).Succeeded,
            HttpStatusCode.OK, $$"""{"data":[{{DirectiveResource("Pending")}}]}""", "GET", "/api/v1/directives/pending", Bearer: true, InstallationHeader: true, ContentType: null),
        ["acknowledge"] = new(
            async api => (await api.AcknowledgeDirectiveAsync(Context, DirectiveId)).Succeeded,
            HttpStatusCode.OK, $$"""{"data":{{DirectiveResource("Acknowledged")}}}""", "POST", "/api/v1/directives/deadbeef-0000-4000-8000-000000000001/acknowledge",
            Bearer: true, InstallationHeader: true, ContentType: null),
        ["directive-event"] = new(
            async api => (await api.SendDirectiveEventAsync(Context, DirectiveId, new ManagerSyncDirectiveEvent(
                EventId, ManagerSyncDirectiveStatus.Completed, LocalTime, "Moved.", new JsonObject { ["feature_status"] = "Implementation" }))).Succeeded,
            HttpStatusCode.Created, $$"""{"event_id":"facade00-0000-4000-8000-000000000003","directive":{{DirectiveResource("Completed")}}}""",
            "POST", "/api/v1/directives/deadbeef-0000-4000-8000-000000000001/events", Bearer: true, InstallationHeader: true, "application/json",
            JsonBody: """
                {"source_event_id":"facade00-0000-4000-8000-000000000002","new_status":"Completed","message":"Moved.",
                 "result":{"feature_status":"Implementation"},"occurred_at":"2026-12-05T10:30:45Z"}
                """),
    };

    public static TheoryData<string> WireCaseNames() => new(WireCases.Keys);

    [Theory]
    [MemberData(nameof(WireCaseNames))]
    public async Task SendsExactWireShapes(string name)
    {
        var expected = WireCases[name];
        var handler = ManagerSyncFakeHandler.Json(expected.ResponseStatus, expected.ResponseBody);
        var api = new ManagerSyncApi(() => new HttpClient(handler));

        var succeeded = await expected.Call(api);

        Assert.True(succeeded, $"{name}: the scripted success response was not read as success");
        var sent = Assert.Single(handler.Requests);
        Assert.Equal(expected.Method, sent.Method.Method);
        Assert.Equal(expected.Path, sent.Uri.AbsolutePath);
        Assert.Equal("", sent.Uri.Query);
        Assert.Equal("manager.example.test", sent.Uri.Host);
        Assert.Equal("application/json", sent.Header("Accept"));
        Assert.Equal(expected.Bearer ? $"Bearer {AccessToken}" : null, sent.Header("Authorization"));
        Assert.Equal(expected.InstallationHeader ? "8f14e45f-ceea-467f-a0e6-5b9a1d2c3b4a" : null, sent.Header("X-Installation-Key"));
        Assert.Equal(expected.ContentType, sent.ContentType);

        if (expected.JsonBody is not null)
        {
            var actual = JsonNode.Parse(sent.Body!)!;
            var wanted = JsonNode.Parse(expected.JsonBody)!;
            if (actual["payload_hash"] is { } hash)
            {
                var records = actual["records"]!.ToJsonString();
                Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(records))), hash.GetValue<string>());
                wanted["payload_hash"] = hash.GetValue<string>();
            }

            Assert.True(JsonNode.DeepEquals(wanted, actual), $"{name}: sent {actual.ToJsonString()}");
        }
        else if (expected.FormBody is not null)
        {
            var form = sent.Body!.Split('&').Select(p => p.Split('=', 2))
                .ToDictionary(p => WebUtility.UrlDecode(p[0]), p => WebUtility.UrlDecode(p[1]));
            Assert.Equal(expected.FormBody.OrderBy(p => p.Key), form.OrderBy(p => p.Key));
        }
        else
        {
            Assert.True(string.IsNullOrEmpty(sent.Body), $"{name}: unexpected body {sent.Body}");
        }
    }

    private static readonly Dictionary<string, Func<IManagerSyncApi, Task<ManagerSyncError?>>> Endpoints = new()
    {
        ["discovery"] = async api => (await api.GetDiscoveryAsync(Origin)).Error,
        ["token-refresh"] = async api => (await api.RefreshTokenAsync(new ManagerSyncTokenRefresh(TokenUrl, ClientId, RefreshToken))).Error,
        ["token-code"] = async api => (await api.ExchangeCodeAsync(new ManagerSyncCodeExchange(TokenUrl, ClientId, AuthorizationCode, CodeVerifier, RedirectUri))).Error,
        ["register"] = async api => (await api.RegisterAsync(Context, new ManagerSyncRegistration(InstallationKey, "Mac", "mac.local", 60))).Error,
        ["current"] = async api => (await api.GetCurrentInstallationAsync(Context)).Error,
        ["heartbeat"] = async api => (await api.HeartbeatAsync(Context, new ManagerSyncHeartbeat(60))).Error,
        ["session"] = async api => (await api.CreateSessionAsync(Context, new ManagerSyncSessionRequest(ClientRequestId, ManagerSyncType.Incremental, Epoch))).Error,
        ["batch"] = async api => (await api.PutBatchAsync(Context, SessionId, 3, new ManagerSyncBatch("projects", []))).Error,
        ["acknowledge"] = async api => (await api.AcknowledgeDirectiveAsync(Context, DirectiveId)).Error,
    };

    [Theory]
    // Research T1 error table, messages copied from EnsureInstallationBound, InstallationController and SyncService.
    [InlineData("current", 401, """{"message":"Unauthenticated."}""", ManagerSyncErrorKind.Unauthenticated)]
    [InlineData("register", 401, """{"message":"An OAuth access token is required."}""", ManagerSyncErrorKind.Unauthenticated)]
    [InlineData("current", 403, """{"message":"Invalid scope(s) provided."}""", ManagerSyncErrorKind.ScopeMissing)]
    [InlineData("current", 400, """{"message":"The X-Installation-Key header is required."}""", ManagerSyncErrorKind.InstallationKeyMissing)]
    [InlineData("heartbeat", 404, """{"message":"Unknown installation."}""", ManagerSyncErrorKind.UnknownInstallation)]
    [InlineData("current", 403, """{"message":"This token is not authorized for the installation."}""", ManagerSyncErrorKind.NotAuthorizedForInstallation)]
    [InlineData("current", 403, """{"message":"The installation has been disconnected."}""", ManagerSyncErrorKind.Disconnected)]
    [InlineData("current", 403, """{"message":"The installation is disabled."}""", ManagerSyncErrorKind.Disabled)]
    [InlineData("register", 403, """{"message":"This installation key is registered to another account."}""", ManagerSyncErrorKind.OwnedByOtherAccount)]
    [InlineData("batch", 409, """{"message":"The synchronization session has already finished."}""", ManagerSyncErrorKind.Conflict)]
    [InlineData("batch", 409, """{"message":"Batch 3 was already received with different content."}""", ManagerSyncErrorKind.Conflict)]
    [InlineData("batch", 409, """{"message":"Source epoch changed for [projects]; a full synchronization is required."}""", ManagerSyncErrorKind.EpochConflict)]
    [InlineData("session", 422, """{"message":"The sync type field is required.","errors":{"sync_type":["The sync type field is required."]}}""", ManagerSyncErrorKind.Validation)]
    [InlineData("batch", 413, "<html><body>413 Request Entity Too Large</body></html>", ManagerSyncErrorKind.PayloadTooLarge)]
    [InlineData("batch", 404, """{"message":"Not Found"}""", ManagerSyncErrorKind.NotFound)]
    [InlineData("acknowledge", 404, """{"message":"No query results for model [App\\Models\\Directive]."}""", ManagerSyncErrorKind.NotFound)]
    [InlineData("discovery", 404, """{"message":"Desktop client is not configured."}""", ManagerSyncErrorKind.DesktopClientNotConfigured)]
    [InlineData("discovery", 429, """{"message":"Too Many Attempts."}""", ManagerSyncErrorKind.RateLimited)]
    [InlineData("current", 418, """{"message":"I'm a teapot"}""", ManagerSyncErrorKind.Unexpected)]
    // R13: a 5xx is a server failure on every route, even when the body says "Unauthenticated." (production today, Spec C7).
    [InlineData("current", 500, """{"message":"Unauthenticated."}""", ManagerSyncErrorKind.ServerFailure)]
    [InlineData("current", 500, """{"message":"Server Error"}""", ManagerSyncErrorKind.ServerFailure)]
    [InlineData("register", 503, "<html>Service Unavailable</html>", ManagerSyncErrorKind.ServerFailure)]
    [InlineData("batch", 500, """{"message":"SQLSTATE[HY000]: General error"}""", ManagerSyncErrorKind.ServerFailure)]
    [InlineData("discovery", 502, "Bad Gateway", ManagerSyncErrorKind.ServerFailure)]
    // Token endpoint: only invalid_grant means the grant is gone (R13); invalid_client is the one documented exception
    // (the desktop client itself was removed, so no refresh can ever succeed). Every other 4xx backs off.
    [InlineData("token-refresh", 400, """{"error":"invalid_grant","error_description":"The refresh token is invalid.","hint":"Token has been revoked","message":"The refresh token is invalid."}""", ManagerSyncErrorKind.InvalidGrant)]
    [InlineData("token-code", 400, """{"error":"invalid_grant","error_description":"The authorization code has expired.","message":"x"}""", ManagerSyncErrorKind.InvalidGrant)]
    [InlineData("token-refresh", 401, """{"error":"invalid_client","error_description":"Client authentication failed","message":"Client authentication failed"}""", ManagerSyncErrorKind.OAuthRejected)]
    [InlineData("token-refresh", 429, """{"message":"Too Many Attempts."}""", ManagerSyncErrorKind.RateLimited)]
    [InlineData("token-refresh", 500, """{"message":"Server Error"}""", ManagerSyncErrorKind.ServerFailure)]
    [InlineData("token-refresh", 401, """{"message":"Unauthenticated."}""", ManagerSyncErrorKind.ServerFailure)]
    [InlineData("token-refresh", 403, "<html><body>403 Forbidden</body></html>", ManagerSyncErrorKind.ServerFailure)]
    [InlineData("token-refresh", 404, "<html><body>404 Not Found</body></html>", ManagerSyncErrorKind.ServerFailure)]
    [InlineData("token-refresh", 405, "", ManagerSyncErrorKind.ServerFailure)]
    [InlineData("token-refresh", 400, """{"error":"invalid_request","error_description":"x"}""", ManagerSyncErrorKind.ServerFailure)]
    [InlineData("token-code", 403, "<html>WAF block</html>", ManagerSyncErrorKind.ServerFailure)]
    public async Task ClassifiesEveryErrorRow(string endpoint, int status, string body, ManagerSyncErrorKind expected)
    {
        var handler = new ManagerSyncFakeHandler(_ => new HttpResponseMessage((HttpStatusCode)status)
        {
            Content = new StringContent(body, Encoding.UTF8, body.StartsWith('{') ? "application/json" : "text/html"),
        });
        var api = new ManagerSyncApi(() => new HttpClient(handler));

        var error = await Endpoints[endpoint](api);

        Assert.NotNull(error);
        Assert.Equal(expected, error.Kind);
        Assert.Equal(status, error.HttpStatus);
        if (status >= 500 || endpoint.StartsWith("token", StringComparison.Ordinal))
        {
            // Server bodies on 5xx and anything from a token call never reach a message the API could return.
            Assert.DoesNotContain("SQLSTATE", error.Message);
            Assert.DoesNotContain("revoked", error.Message);
            Assert.DoesNotContain("expired", error.Message);
            Assert.DoesNotContain("Client authentication failed", error.Message);
        }

        if (expected == ManagerSyncErrorKind.Validation)
        {
            Assert.Equal(["The sync type field is required."], error.ValidationErrors!["sync_type"]);
        }
    }

    [Theory]
    [InlineData("current")]
    [InlineData("token-refresh")]
    public async Task TimeoutAndUnreachableAreServerFailures(string endpoint)
    {
        var hanging = new ManagerSyncApi(() => new HttpClient(new HangingHttpHandler()),
            new ManagerSyncTimeouts(TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(100)));
        var unreachable = new ManagerSyncApi(() => new HttpClient(new ManagerSyncFakeHandler(
            _ => throw new HttpRequestException($"Connection refused (Bearer {AccessToken})"))));

        var timedOut = await Endpoints[endpoint](hanging);
        var refused = await Endpoints[endpoint](unreachable);

        Assert.Equal(ManagerSyncErrorKind.ServerFailure, timedOut!.Kind);
        Assert.Equal(ManagerSyncErrorKind.ServerFailure, refused!.Kind);
        Assert.DoesNotContain(AccessToken, refused.Message);
    }

    [Theory]
    [InlineData("Failed", ManagerSyncBatchStatus.Failed)]
    [InlineData("Received", ManagerSyncBatchStatus.Received)]
    [InlineData("Processed", ManagerSyncBatchStatus.Processed)]
    public async Task ReadsBodyStatusNotHttpStatus(string bodyStatus, ManagerSyncBatchStatus expected)
    {
        // A same-hash re-send returns the stored batch with HTTP 200 whatever its status (Research T1).
        var batchApi = new ManagerSyncApi(() => new HttpClient(ManagerSyncFakeHandler.Json(HttpStatusCode.OK, BatchResponse(bodyStatus))));
        var ackApi = new ManagerSyncApi(() => new HttpClient(ManagerSyncFakeHandler.Json(HttpStatusCode.OK, $$"""{"data":{{DirectiveResource("Expired")}}}""")));

        var batch = await batchApi.PutBatchAsync(Context, SessionId, 3, new ManagerSyncBatch("projects", []));
        var ack = await ackApi.AcknowledgeDirectiveAsync(Context, DirectiveId);

        Assert.True(batch.Succeeded);
        Assert.Equal(200, batch.HttpStatus);
        Assert.Equal(expected, batch.Value!.Status);
        Assert.Equal(expected == ManagerSyncBatchStatus.Processed, batch.Value.IsProcessed);
        Assert.True(ack.Succeeded);
        Assert.Equal(ManagerSyncDirectiveStatus.Expired, ack.Value!.Status);
        Assert.True(ack.Value.IsTerminal);
    }

    [Fact]
    public async Task NeverLogsTokens()
    {
        string[] secrets = [AccessToken, RefreshToken, AuthorizationCode, CodeVerifier];
        var echo = string.Join(" ", secrets);
        var log = new ManagerSyncCapturingLog();
        var errors = new List<ManagerSyncError>();
        // A hostile Manager that echoes every secret back in each failure body, and a network layer that puts them in exception text.
        Func<HttpRequestMessage, HttpResponseMessage>[] failures =
        [
            _ => new HttpResponseMessage(HttpStatusCode.InternalServerError) { Content = new StringContent($$"""{"message":"{{echo}}"}""") },
            _ => new HttpResponseMessage(HttpStatusCode.Unauthorized) { Content = new StringContent($$"""{"message":"Unauthenticated. {{echo}}"}""") },
            _ => new HttpResponseMessage(HttpStatusCode.BadRequest) { Content = new StringContent($$"""{"error":"invalid_grant","error_description":"{{echo}}","message":"{{echo}}"}""") },
            _ => throw new HttpRequestException($"Connection refused: {echo}"),
        ];

        foreach (var respond in failures)
        {
            var api = new ManagerSyncApi(() => new HttpClient(new ManagerSyncFakeHandler(respond)), log: log);
            foreach (var call in Endpoints.Values)
            {
                errors.Add((await call(api))!);
            }
        }

        var timedOut = new ManagerSyncApi(() => new HttpClient(new HangingHttpHandler()),
            new ManagerSyncTimeouts(TimeSpan.FromMilliseconds(50), TimeSpan.FromMilliseconds(50)), log);
        errors.Add((await timedOut.RefreshTokenAsync(new ManagerSyncTokenRefresh(TokenUrl, ClientId, RefreshToken))).Error!);

        // Every failure is logged once, with the route and the kind, so the log is useful without the secrets.
        Assert.Equal(errors.Count, log.Entries.Count);
        Assert.All(log.Entries, e => Assert.Equal(Microsoft.Extensions.Logging.LogLevel.Warning, e.Level));
        Assert.Contains(log.Entries, e => e.Message.Contains("/api/v1/installations/current") && e.Message.Contains(nameof(ManagerSyncErrorKind.ServerFailure)));
        Assert.Contains(log.Entries, e => e.Message.Contains("/oauth/token") && e.Message.Contains(nameof(ManagerSyncErrorKind.InvalidGrant)));

        var everything = string.Join("\n",
            log.AllText(),
            string.Join("\n", errors.Select(e => $"{e.Message} {e}")),
            Context.ToString(),
            new ManagerSyncCodeExchange(TokenUrl, ClientId, AuthorizationCode, CodeVerifier, RedirectUri).ToString(),
            new ManagerSyncTokenRefresh(TokenUrl, ClientId, RefreshToken).ToString(),
            new ManagerSyncTokenResponse("Bearer", 3600, AccessToken, RefreshToken).ToString());
        foreach (var secret in secrets)
        {
            Assert.DoesNotContain(secret, everything);
        }
    }

    [Fact]
    public void TokenCallsGetSixtySecondsOthersThirty()
    {
        Assert.Equal(TimeSpan.FromSeconds(30), ManagerSyncTimeouts.Default.Api);
        Assert.Equal(TimeSpan.FromSeconds(60), ManagerSyncTimeouts.Default.Token);
    }

    [Fact]
    public async Task CallerCancellationIsNotAServerFailure()
    {
        var api = new ManagerSyncApi(() => new HttpClient(new HangingHttpHandler()));
        using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => api.GetCurrentInstallationAsync(Context, cancel.Token));
    }

    /// <summary>
    /// Integration defect D1 (TASK-162): on a brand-new installation Manager answers register with 201 before reloading
    /// the model, so the database defaults <c>is_enabled</c> and <c>remote_directives_enabled</c> arrive as null. The
    /// client must still read the registration, and a missing directive flag must never count as enabled.
    /// </summary>
    [Fact]
    public async Task RegisterAcceptsNullDatabaseDefaultsOnAFreshInstallation()
    {
        var fresh = InstallationResource
            .Replace("\"is_enabled\":true", "\"is_enabled\":null")
            .Replace("\"remote_directives_enabled\":false", "\"remote_directives_enabled\":null");
        var api = new ManagerSyncApi(() => new HttpClient(ManagerSyncFakeHandler.Json(HttpStatusCode.Created, $$"""{"data":{{fresh}}}""")));

        var result = await api.RegisterAsync(Context, new ManagerSyncRegistration(InstallationKey, "Mac", "mac.local", 60));

        Assert.True(result.Succeeded, result.Error?.ToString());
        Assert.Null(result.Value!.RemoteDirectivesEnabled);
    }

    /// <summary>
    /// Integration defect D1, second site: a new sync session is answered with 201 before Manager reloads the model, so
    /// the four record counts (database default 0) arrive as null. The client must still open the session.
    /// </summary>
    [Fact]
    public async Task CreateSessionAcceptsNullRecordCounts()
    {
        var fresh = SessionResource
            .Replace("\"records_received\":0", "\"records_received\":null")
            .Replace("\"records_created\":0", "\"records_created\":null")
            .Replace("\"records_updated\":0", "\"records_updated\":null")
            .Replace("\"records_deleted\":0", "\"records_deleted\":null");
        Assert.DoesNotContain("\"records_received\":0", fresh);
        var api = new ManagerSyncApi(() => new HttpClient(ManagerSyncFakeHandler.Json(HttpStatusCode.Created, $$"""{"data":{{fresh}}}""")));

        var result = await api.CreateSessionAsync(Context, new ManagerSyncSessionRequest(ClientRequestId, ManagerSyncType.Incremental, Epoch));

        Assert.True(result.Succeeded, result.Error?.ToString());
        Assert.Equal(ManagerSyncSessionStatus.Started, result.Value!.Status);
    }
}
