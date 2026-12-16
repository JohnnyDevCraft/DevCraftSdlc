namespace DevCraft.Core.ManagerSync.Api;

/// <summary>
/// DevCraft Manager's API, one method per endpoint, written against Manager's code (Research T1). Nothing is stored:
/// the origin, access token and installation key come with each call, so token management and the sync loop sit on top.
/// No method throws for an HTTP, network or timeout failure; the result carries a classified <see cref="ManagerSyncError"/>.
/// Only the caller's own cancellation throws.
/// </summary>
public interface IManagerSyncApi
{
    /// <summary><c>GET /api/v1/oauth/desktop-client</c>, unauthenticated.</summary>
    Task<ManagerSyncResult<ManagerSyncDiscovery>> GetDiscoveryAsync(Uri origin, CancellationToken cancellationToken = default);

    /// <summary><c>POST {token_url}</c> with the <c>authorization_code</c> grant, form-encoded.</summary>
    Task<ManagerSyncResult<ManagerSyncTokenResponse>> ExchangeCodeAsync(ManagerSyncCodeExchange request, CancellationToken cancellationToken = default);

    /// <summary><c>POST {token_url}</c> with the <c>refresh_token</c> grant, form-encoded.</summary>
    Task<ManagerSyncResult<ManagerSyncTokenResponse>> RefreshTokenAsync(ManagerSyncTokenRefresh request, CancellationToken cancellationToken = default);

    /// <summary><c>POST /api/v1/installations/register</c> (bearer only, no installation header). 201 first time, 200 after.</summary>
    Task<ManagerSyncResult<ManagerSyncInstallation>> RegisterAsync(ManagerSyncCallContext context, ManagerSyncRegistration registration, CancellationToken cancellationToken = default);

    /// <summary><c>GET /api/v1/installations/current</c>; the only place <c>remote_directives_enabled</c> can be read.</summary>
    Task<ManagerSyncResult<ManagerSyncInstallation>> GetCurrentInstallationAsync(ManagerSyncCallContext context, CancellationToken cancellationToken = default);

    /// <summary><c>POST /api/v1/installations/heartbeat</c>.</summary>
    Task<ManagerSyncResult<ManagerSyncHeartbeatResult>> HeartbeatAsync(ManagerSyncCallContext context, ManagerSyncHeartbeat heartbeat, CancellationToken cancellationToken = default);

    /// <summary><c>POST /api/v1/installations/disconnect</c>; revokes the grant on Manager.</summary>
    Task<ManagerSyncResult<ManagerSyncMessage>> DisconnectAsync(ManagerSyncCallContext context, CancellationToken cancellationToken = default);

    /// <summary><c>GET /api/v1/sync/cursors</c>.</summary>
    Task<ManagerSyncResult<IReadOnlyList<ManagerSyncCursor>>> GetCursorsAsync(ManagerSyncCallContext context, CancellationToken cancellationToken = default);

    /// <summary><c>POST /api/v1/sync/sessions</c>. 201 for a new session, 200 for an existing one returned as it is.</summary>
    Task<ManagerSyncResult<ManagerSyncSession>> CreateSessionAsync(ManagerSyncCallContext context, ManagerSyncSessionRequest request, CancellationToken cancellationToken = default);

    /// <summary><c>PUT /api/v1/sync/sessions/{id}/batches/{n}</c>. Read the body status: only Processed is success.</summary>
    Task<ManagerSyncResult<ManagerSyncBatchResult>> PutBatchAsync(ManagerSyncCallContext context, Guid sessionId, int batchNumber, ManagerSyncBatch batch, CancellationToken cancellationToken = default);

    /// <summary><c>POST /api/v1/sync/sessions/{id}/complete</c> with Completed, Partial or Failed.</summary>
    Task<ManagerSyncResult<ManagerSyncSession>> CompleteSessionAsync(ManagerSyncCallContext context, Guid sessionId, ManagerSyncSessionCompletion completion, CancellationToken cancellationToken = default);

    /// <summary><c>GET /api/v1/directives/pending</c>: Pending and Acknowledged directives (Acknowledged ones come back every poll).</summary>
    Task<ManagerSyncResult<IReadOnlyList<ManagerSyncDirective>>> GetPendingDirectivesAsync(ManagerSyncCallContext context, CancellationToken cancellationToken = default);

    /// <summary><c>POST /api/v1/directives/{id}/acknowledge</c>. Always 200; the body status may be Expired or already terminal.</summary>
    Task<ManagerSyncResult<ManagerSyncDirective>> AcknowledgeDirectiveAsync(ManagerSyncCallContext context, Guid directiveId, CancellationToken cancellationToken = default);

    /// <summary><c>POST /api/v1/directives/{id}/events</c>. Always 201; a repeated source event id changes nothing.</summary>
    Task<ManagerSyncResult<ManagerSyncDirectiveEventResult>> SendDirectiveEventAsync(ManagerSyncCallContext context, Guid directiveId, ManagerSyncDirectiveEvent directiveEvent, CancellationToken cancellationToken = default);

    /// <summary>
    /// One page of <c>GET /api/v1/sync/inventory</c> for one entity type (wire name), after <paramref name="cursor"/>; only
    /// when Manager advertises <c>sync-inventory</c> (WI-151).
    /// </summary>
    Task<ManagerSyncResult<ManagerSyncInventoryPage>> GetInventoryAsync(ManagerSyncCallContext context, string entityType, string? cursor, CancellationToken cancellationToken = default);
}
