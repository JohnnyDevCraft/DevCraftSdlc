namespace DevCraft.Core.Tests.ManagerSync;

/// <summary>Fixed inputs and Manager response bodies copied from Manager's resources (Research T1).</summary>
public static class ManagerSyncWireSamples
{
    public const string AccessToken = "fake-access-token-Zq9wX3";
    public const string RefreshToken = "fake-refresh-token-Lm4pK7";
    public const string AuthorizationCode = "fake-auth-code-Rt5yU8";
    public const string CodeVerifier = "fake-code-verifier-Hj2kL6";
    public const string ClientId = "0193a4f2-7c1d-7e55-9a0b-1f2e3d4c5b6a";
    public const string RedirectUri = "http://127.0.0.1:53682/callback";

    public static readonly Uri Origin = new("https://manager.example.test");
    public static readonly Uri TokenUrl = new("https://manager.example.test/oauth/token");

    // Parsed from upper case so a test fails if the client ever sends the raw text instead of the lowercase form.
    public static readonly Guid InstallationKey = Guid.Parse("8F14E45F-CEEA-467F-A0E6-5B9A1D2C3B4A");
    public static readonly Guid SessionId = Guid.Parse("0D6B1C9E-2F3A-4B5C-8D7E-9F0A1B2C3D4E");
    public static readonly Guid ClientRequestId = Guid.Parse("A1B2C3D4-E5F6-4A7B-8C9D-0E1F2A3B4C5D");
    public static readonly Guid Epoch = Guid.Parse("C0FFEE00-1234-4ABC-9DEF-00112233AABB");
    public static readonly Guid DirectiveId = Guid.Parse("DEADBEEF-0000-4000-8000-000000000001");
    public static readonly Guid EventId = Guid.Parse("FACADE00-0000-4000-8000-000000000002");
    public static readonly Guid RecordId = Guid.Parse("ABCDEF01-2345-4678-9ABC-DEF012345678");

    // 12:30:45 at +02:00 must go out as 10:30:45Z.
    public static readonly DateTimeOffset LocalTime = new(2026, 12, 5, 12, 30, 45, TimeSpan.FromHours(2));

    public const string InstallationResource = """
        {"id":"9a1b2c3d-0000-4000-8000-000000000010","installation_key":"8f14e45f-ceea-467f-a0e6-5b9a1d2c3b4a",
         "name":"Mac","hostname":"mac.local","description":null,"operating_system":"macOS","devcraft_version":"2.0.0",
         "service_version":"2.0.0","source_schema_version":10,"protocol_version":"1","sync_interval_seconds":60,
         "status":"Online","is_enabled":true,"remote_directives_enabled":false,"registered_at":"2026-12-05T10:00:00+00:00",
         "last_heartbeat_at":null,"last_successful_sync_at":null}
        """;

    public const string SessionResource = """
        {"id":"0d6b1c9e-2f3a-4b5c-8d7e-9f0a1b2c3d4e","client_request_id":"a1b2c3d4-e5f6-4a7b-8c9d-0e1f2a3b4c5d",
         "sync_type":"Incremental","status":"Started","source_epoch":"c0ffee00-1234-4abc-9def-00112233aabb",
         "records_received":0,"records_created":0,"records_updated":0,"records_deleted":0,
         "started_at":"2026-12-05T10:00:00+00:00","completed_at":null,"error_message":null}
        """;

    public static string DirectiveResource(string status) => $$"""
        {"id":"deadbeef-0000-4000-8000-000000000001","type":"MoveFeature","source":"Manager","status":"{{status}}",
         "work_item_source_id":null,"feature_source_id":"abcdef01-2345-4678-9abc-def012345678","instructions":null,
         "target_status":"Implementation","expected_status":"Planning","expected_source_revision":42,"payload":null,
         "idempotency_key":null,"available_at":null,"expires_at":"2026-12-06T10:00:00+00:00","acknowledged_at":null,
         "completed_at":null,"last_error":null,"result":null,"created_at":"2026-12-05T10:00:00+00:00"}
        """;

    public static string BatchResponse(string status) => $$"""
        {"batch_number":3,"entity_type":"projects","status":"{{status}}","record_count":1,"session":{{SessionResource}}}
        """;

    public const string DiscoveryDocument = """
        {"client_id":"0193a4f2-7c1d-7e55-9a0b-1f2e3d4c5b6a","authorize_url":"https://manager.example.test/oauth/authorize",
         "token_url":"https://manager.example.test/oauth/token","redirect_uri":"http://127.0.0.1:53682/callback",
         "scopes":["sync"],"pkce":"S256","protocol_version":"1","capabilities":[]}
        """;

    public const string TokenResponse = """
        {"token_type":"Bearer","expires_in":3600,"access_token":"fake-access-token-Zq9wX3","refresh_token":"fake-refresh-token-Lm4pK7"}
        """;

    /// <summary>Manager's 422 for a record whose parent has not been synchronized (WI-151, <c>SyncRecordRejectedException</c>).</summary>
    public const string MissingParentRejection = """
        {"message":"Referenced projects record 0193a4f2-0000-7000-8000-000000000001 has not been synchronized.",
         "errors":{"records.0.data.project_source_id":["Referenced projects record 0193a4f2-0000-7000-8000-000000000001 has not been synchronized."]},
         "entity_type":"repos","source_id":"abcdef01-2345-4678-9abc-def012345678","reason":"missing_parent",
         "parent":{"entity_type":"projects","source_id":"0193a4f2-0000-7000-8000-000000000001"}}
        """;

    /// <summary>Manager's 422 for a record whose own data is invalid (WI-151).</summary>
    public const string InvalidRecordRejection = """
        {"message":"The name field is required.","errors":{"records.0.data.name":["The name field is required."]},
         "entity_type":"features","source_id":"abcdef01-2345-4678-9abc-def012345678","reason":"invalid_record"}
        """;

    /// <summary>One inventory page (<c>GET /api/v1/sync/inventory</c>, WI-151).</summary>
    public const string InventoryPage = """
        {"data":[{"source_id":"abcdef01-2345-4678-9abc-def012345678","source_revision":7,"source_epoch":"c0ffee00-1234-4abc-9def-00112233aabb","state":"live"},
                 {"source_id":"deadbeef-0000-4000-8000-000000000001","source_revision":3,"source_epoch":null,"state":"inferred-deleted"}],
         "meta":{"next_cursor":"deadbeef-0000-4000-8000-000000000001"}}
        """;
}
