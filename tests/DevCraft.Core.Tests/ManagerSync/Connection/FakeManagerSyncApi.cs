using DevCraft.Core.ManagerSync.Api;

namespace DevCraft.Core.Tests.ManagerSync.Connection;

/// <summary>A scripted <see cref="IManagerSyncApi"/> for the connection and token tests; no HTTP at all.</summary>
public sealed class FakeManagerSyncApi : IManagerSyncApi
{
    private int _discoveryCalls;
    private int _refreshCalls;
    private int _exchangeCalls;

    public Func<Uri, ManagerSyncResult<ManagerSyncDiscovery>>? Discovery { get; set; }

    public Func<ManagerSyncCodeExchange, ManagerSyncResult<ManagerSyncTokenResponse>>? Exchange { get; set; }

    public Func<ManagerSyncTokenRefresh, Task<ManagerSyncResult<ManagerSyncTokenResponse>>>? Refresh { get; set; }

    /// <summary>A refresh that sees the cancellation token it was sent with; used instead of <see cref="Refresh"/> when set.</summary>
    public Func<ManagerSyncTokenRefresh, CancellationToken, Task<ManagerSyncResult<ManagerSyncTokenResponse>>>? RefreshWithCancellation { get; set; }

    /// <summary>The cancellation token each code exchange was sent with.</summary>
    public List<CancellationToken> ExchangeCancellations { get; } = [];

    public Func<ManagerSyncCallContext, ManagerSyncResult<ManagerSyncInstallation>>? Register { get; set; }

    /// <summary>Called on every call with a short name, for ordering assertions.</summary>
    public Action<string>? OnCall { get; set; }

    public int DiscoveryCalls => _discoveryCalls;

    public int RefreshCalls => _refreshCalls;

    public int ExchangeCalls => _exchangeCalls;

    public List<ManagerSyncTokenRefresh> Refreshes { get; } = [];

    public Task<ManagerSyncResult<ManagerSyncDiscovery>> GetDiscoveryAsync(Uri origin, CancellationToken cancellationToken = default)
    {
        Interlocked.Increment(ref _discoveryCalls);
        OnCall?.Invoke("discovery");
        return Task.FromResult(Discovery?.Invoke(origin) ?? throw new InvalidOperationException("Discovery not scripted."));
    }

    public Task<ManagerSyncResult<ManagerSyncTokenResponse>> ExchangeCodeAsync(ManagerSyncCodeExchange request, CancellationToken cancellationToken = default)
    {
        Interlocked.Increment(ref _exchangeCalls);
        ExchangeCancellations.Add(cancellationToken);
        OnCall?.Invoke("exchange");
        return Task.FromResult(Exchange?.Invoke(request) ?? throw new InvalidOperationException("Exchange not scripted."));
    }

    public Task<ManagerSyncResult<ManagerSyncTokenResponse>> RefreshTokenAsync(ManagerSyncTokenRefresh request, CancellationToken cancellationToken = default)
    {
        Interlocked.Increment(ref _refreshCalls);
        lock (Refreshes)
        {
            Refreshes.Add(request);
        }

        OnCall?.Invoke("refresh");
        if (RefreshWithCancellation is { } refresh)
        {
            return refresh(request, cancellationToken);
        }

        return Refresh?.Invoke(request) ?? throw new InvalidOperationException("Refresh not scripted.");
    }

    public Task<ManagerSyncResult<ManagerSyncInstallation>> RegisterAsync(ManagerSyncCallContext context, ManagerSyncRegistration registration, CancellationToken cancellationToken = default)
    {
        OnCall?.Invoke("register:" + context.AccessToken);
        return Task.FromResult(Register?.Invoke(context) ?? throw new InvalidOperationException("Register not scripted."));
    }

    public static ManagerSyncResult<ManagerSyncTokenResponse> Tokens(string access, string? refresh, int expiresIn = 43_200) =>
        ManagerSyncResult<ManagerSyncTokenResponse>.Success(new ManagerSyncTokenResponse("Bearer", expiresIn, access, refresh), 200);

    public static ManagerSyncResult<ManagerSyncTokenResponse> TokenError(ManagerSyncErrorKind kind, int status) =>
        ManagerSyncResult<ManagerSyncTokenResponse>.Failure(new ManagerSyncError(kind, status, "Token call failed."));

    public Task<ManagerSyncResult<ManagerSyncInstallation>> GetCurrentInstallationAsync(ManagerSyncCallContext context, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<ManagerSyncResult<ManagerSyncHeartbeatResult>> HeartbeatAsync(ManagerSyncCallContext context, ManagerSyncHeartbeat heartbeat, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<ManagerSyncResult<ManagerSyncMessage>> DisconnectAsync(ManagerSyncCallContext context, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<ManagerSyncResult<ManagerSyncInventoryPage>> GetInventoryAsync(ManagerSyncCallContext context, string entityType, string? cursor, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<ManagerSyncResult<IReadOnlyList<ManagerSyncCursor>>> GetCursorsAsync(ManagerSyncCallContext context, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<ManagerSyncResult<ManagerSyncSession>> CreateSessionAsync(ManagerSyncCallContext context, ManagerSyncSessionRequest request, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<ManagerSyncResult<ManagerSyncBatchResult>> PutBatchAsync(ManagerSyncCallContext context, Guid sessionId, int batchNumber, ManagerSyncBatch batch, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<ManagerSyncResult<ManagerSyncSession>> CompleteSessionAsync(ManagerSyncCallContext context, Guid sessionId, ManagerSyncSessionCompletion completion, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<ManagerSyncResult<IReadOnlyList<ManagerSyncDirective>>> GetPendingDirectivesAsync(ManagerSyncCallContext context, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<ManagerSyncResult<ManagerSyncDirective>> AcknowledgeDirectiveAsync(ManagerSyncCallContext context, Guid directiveId, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<ManagerSyncResult<ManagerSyncDirectiveEventResult>> SendDirectiveEventAsync(ManagerSyncCallContext context, Guid directiveId, ManagerSyncDirectiveEvent directiveEvent, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();
}
