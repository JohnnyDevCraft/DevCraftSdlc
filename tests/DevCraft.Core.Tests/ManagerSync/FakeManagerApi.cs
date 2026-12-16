using DevCraft.Core.ManagerSync.Api;

namespace DevCraft.Core.Tests.ManagerSync;

/// <summary>
/// An in-memory Manager for the sync engine tests: records every call with its context, answers sessions, batches,
/// heartbeat, current installation and discovery, and lets a test script failures. Batches are Processed by default.
/// </summary>
internal sealed class FakeManagerApi : IManagerSyncApi
{
    private readonly Lock _gate = new();

    public List<ManagerSyncSessionRequest> SessionRequests { get; } = [];

    public List<ManagerSyncSession> Sessions { get; } = [];

    public List<FakeManagerBatchCall> Batches { get; } = [];

    public List<(Guid SessionId, ManagerSyncSessionCompletion Completion)> Completions { get; } = [];

    public List<ManagerSyncHeartbeat> Heartbeats { get; } = [];

    public List<ManagerSyncCallContext> Contexts { get; } = [];

    public List<string> Calls { get; } = [];

    public int DiscoveryCalls { get; private set; }

    /// <summary>Overrides the session create answer; return null for the default (a new Started session).</summary>
    public Func<ManagerSyncSessionRequest, ManagerSyncResult<ManagerSyncSession>?>? OnCreateSession { get; set; }

    /// <summary>Overrides the batch answer; return null for the default (Processed).</summary>
    public Func<FakeManagerBatchCall, ManagerSyncResult<ManagerSyncBatchResult>?>? OnPutBatch { get; set; }

    public Func<ManagerSyncResult<ManagerSyncHeartbeatResult>?>? OnHeartbeat { get; set; }

    public Func<ManagerSyncResult<ManagerSyncInstallation>?>? OnCurrent { get; set; }

    public Func<ManagerSyncResult<ManagerSyncDiscovery>>? OnDiscovery { get; set; }

    /// <summary>Answers an inventory page for an entity type and cursor; null means an empty last page (WI-151).</summary>
    public Func<string, string?, ManagerSyncInventoryPage?>? OnInventory { get; set; }

    /// <summary>When set, every inventory call fails with this error.</summary>
    public ManagerSyncError? InventoryFailure { get; set; }

    public List<(string EntityType, string? Cursor)> InventoryCalls { get; } = [];

    public DateTimeOffset ServerTime { get; set; } = new(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);

    public bool RemoteDirectivesEnabled { get; set; }

    /// <summary>Batches that came back Processed, flattened to their records.</summary>
    public IEnumerable<ManagerSyncWireRecord> ProcessedRecords => Batches.Where(b => b.Processed).SelectMany(b => b.Batch.Records);

    public static ManagerSyncResult<T> Fail<T>(ManagerSyncErrorKind kind, int? status, string message) =>
        ManagerSyncResult<T>.Failure(new ManagerSyncError(kind, status, message));

    public static ManagerSyncSession Session(Guid id, ManagerSyncSessionRequest request, ManagerSyncSessionStatus status) =>
        new(id, request.ClientRequestId, request.SyncType, status, request.SourceEpoch, 0, 0, 0, 0, null, null, null);

    public Task<ManagerSyncResult<ManagerSyncDiscovery>> GetDiscoveryAsync(Uri origin, CancellationToken cancellationToken = default)
    {
        Record("discovery", null);
        DiscoveryCalls++;
        return Task.FromResult(OnDiscovery?.Invoke() ?? Fail<ManagerSyncDiscovery>(ManagerSyncErrorKind.DesktopClientNotConfigured, 404, "Desktop client is not configured."));
    }

    public Task<ManagerSyncResult<ManagerSyncTokenResponse>> ExchangeCodeAsync(ManagerSyncCodeExchange request, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<ManagerSyncResult<ManagerSyncTokenResponse>> RefreshTokenAsync(ManagerSyncTokenRefresh request, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<ManagerSyncResult<ManagerSyncInstallation>> RegisterAsync(ManagerSyncCallContext context, ManagerSyncRegistration registration, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<ManagerSyncResult<ManagerSyncInstallation>> GetCurrentInstallationAsync(ManagerSyncCallContext context, CancellationToken cancellationToken = default)
    {
        Record("current", context);
        return Task.FromResult(OnCurrent?.Invoke() ?? ManagerSyncResult<ManagerSyncInstallation>.Success(Installation(context), 200));
    }

    public Task<ManagerSyncResult<ManagerSyncHeartbeatResult>> HeartbeatAsync(ManagerSyncCallContext context, ManagerSyncHeartbeat heartbeat, CancellationToken cancellationToken = default)
    {
        Record("heartbeat", context);
        lock (_gate)
        {
            Heartbeats.Add(heartbeat);
        }

        return Task.FromResult(OnHeartbeat?.Invoke()
            ?? ManagerSyncResult<ManagerSyncHeartbeatResult>.Success(new ManagerSyncHeartbeatResult(ManagerSyncInstallationStatus.Online, 0, ServerTime), 200));
    }

    public Task<ManagerSyncResult<ManagerSyncMessage>> DisconnectAsync(ManagerSyncCallContext context, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<ManagerSyncResult<IReadOnlyList<ManagerSyncCursor>>> GetCursorsAsync(ManagerSyncCallContext context, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<ManagerSyncResult<ManagerSyncSession>> CreateSessionAsync(ManagerSyncCallContext context, ManagerSyncSessionRequest request, CancellationToken cancellationToken = default)
    {
        Record("session", context);
        lock (_gate)
        {
            SessionRequests.Add(request);
            var result = OnCreateSession?.Invoke(request)
                         ?? ManagerSyncResult<ManagerSyncSession>.Success(Session(Guid.NewGuid(), request, ManagerSyncSessionStatus.Started), 201);
            if (result.Value is { } session)
            {
                Sessions.Add(session);
            }

            return Task.FromResult(result);
        }
    }

    public Task<ManagerSyncResult<ManagerSyncBatchResult>> PutBatchAsync(ManagerSyncCallContext context, Guid sessionId, int batchNumber, ManagerSyncBatch batch, CancellationToken cancellationToken = default)
    {
        Record("batch", context);
        var call = new FakeManagerBatchCall(sessionId, batchNumber, batch);
        var result = OnPutBatch?.Invoke(call) ?? Processed(call);
        call.Processed = result.Value?.IsProcessed == true;
        lock (_gate)
        {
            Batches.Add(call);
        }

        return Task.FromResult(result);
    }

    public Task<ManagerSyncResult<ManagerSyncSession>> CompleteSessionAsync(ManagerSyncCallContext context, Guid sessionId, ManagerSyncSessionCompletion completion, CancellationToken cancellationToken = default)
    {
        Record("complete", context);
        lock (_gate)
        {
            Completions.Add((sessionId, completion));
            var request = SessionRequests[^1];
            return Task.FromResult(ManagerSyncResult<ManagerSyncSession>.Success(Session(sessionId, request, completion.Status), 200));
        }
    }

    public Task<ManagerSyncResult<IReadOnlyList<ManagerSyncDirective>>> GetPendingDirectivesAsync(ManagerSyncCallContext context, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<ManagerSyncResult<ManagerSyncDirective>> AcknowledgeDirectiveAsync(ManagerSyncCallContext context, Guid directiveId, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<ManagerSyncResult<ManagerSyncDirectiveEventResult>> SendDirectiveEventAsync(ManagerSyncCallContext context, Guid directiveId, ManagerSyncDirectiveEvent directiveEvent, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<ManagerSyncResult<ManagerSyncInventoryPage>> GetInventoryAsync(ManagerSyncCallContext context, string entityType, string? cursor, CancellationToken cancellationToken = default)
    {
        Record("inventory", context);
        lock (_gate)
        {
            InventoryCalls.Add((entityType, cursor));
        }

        return Task.FromResult(InventoryFailure is { } failure
            ? ManagerSyncResult<ManagerSyncInventoryPage>.Failure(failure)
            : ManagerSyncResult<ManagerSyncInventoryPage>.Success(OnInventory?.Invoke(entityType, cursor) ?? new ManagerSyncInventoryPage([], null), 200));
    }

    public static ManagerSyncResult<ManagerSyncBatchResult> Processed(FakeManagerBatchCall call) => WithStatus(call, ManagerSyncBatchStatus.Processed);

    public static ManagerSyncResult<ManagerSyncBatchResult> WithStatus(FakeManagerBatchCall call, ManagerSyncBatchStatus status) =>
        ManagerSyncResult<ManagerSyncBatchResult>.Success(
            new ManagerSyncBatchResult(call.BatchNumber, call.Batch.EntityType, status, call.Batch.Records.Count, null!), 200);

    public ManagerSyncInstallation Installation(ManagerSyncCallContext context, ManagerSyncInstallationStatus status = ManagerSyncInstallationStatus.Online, bool enabled = true) =>
        new(Guid.NewGuid(), context.InstallationKey, "Mac", "mac.local", null, null, null, null, 10, "1", 60, status, enabled, RemoteDirectivesEnabled, null, null, null);

    private void Record(string call, ManagerSyncCallContext? context)
    {
        lock (_gate)
        {
            Calls.Add(call);
            if (context is not null)
            {
                Contexts.Add(context);
            }
        }
    }
}
