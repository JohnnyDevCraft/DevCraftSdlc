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
                new ManagerSyncRecord(RecordId, 7, Deleted: false, DeletedAt: null, Data: new JsonObject { ["name"] = "Alpha" }),
                new ManagerSyncRecord(EventId, 8, Deleted: true, DeletedAt: LocalTime, Data: null),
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
}
