using System.Collections.Concurrent;
using DevCraft.Core.ManagerSync.Api;

namespace DevCraft.Service.Tests.ManagerSync.Directives;

/// <summary>
/// Manager's directive endpoints as the executor sees them: a pending list, an acknowledge that answers Acknowledged unless
/// told otherwise, and recorded events. Events can be made to fail (undelivered) or to throw (the process dies mid-call).
/// Every other endpoint is unused here and throws.
/// </summary>
public sealed class FakeDirectiveApi : IManagerSyncApi
{
    private static readonly ManagerSyncError Down = new(ManagerSyncErrorKind.ServerFailure, 503, "Manager is unavailable.");

    public List<ManagerSyncDirective> Pending { get; } = [];

    /// <summary>What acknowledge answers per directive; Acknowledged when absent.</summary>
    public Dictionary<Guid, ManagerSyncDirectiveStatus> AcknowledgeAnswers { get; } = [];

    public ConcurrentQueue<Guid> Acknowledged { get; } = new();

    /// <summary>Every event the executor tried to send, delivered or not, in order.</summary>
    public ConcurrentQueue<(Guid DirectiveId, ManagerSyncDirectiveEvent Event, bool Delivered)> Events { get; } = new();

    public int PendingCalls { get; private set; }

    /// <summary>When true, every event fails as if Manager were down.</summary>
    public bool EventsFail { get; set; }

    /// <summary>When true, every final event fails (the response is lost); InProgress events still go through.</summary>
    public bool FinalEventsFail { get; set; }

    /// <summary>When set, the next final event throws this (a crash after the effect committed), once.</summary>
    public Exception? CrashOnNextFinalEvent { get; set; }

    public IEnumerable<ManagerSyncDirectiveEvent> EventsFor(Guid directiveId) =>
        Events.Where(e => e.DirectiveId == directiveId).Select(e => e.Event);

    public Task<ManagerSyncResult<IReadOnlyList<ManagerSyncDirective>>> GetPendingDirectivesAsync(ManagerSyncCallContext context, CancellationToken cancellationToken = default)
    {
        PendingCalls++;
        return Task.FromResult(ManagerSyncResult<IReadOnlyList<ManagerSyncDirective>>.Success(Pending.ToList(), 200));
    }

    public Task<ManagerSyncResult<ManagerSyncDirective>> AcknowledgeDirectiveAsync(ManagerSyncCallContext context, Guid directiveId, CancellationToken cancellationToken = default)
    {
        Acknowledged.Enqueue(directiveId);
        var directive = Pending.FirstOrDefault(d => d.Id == directiveId) ?? FakeDirectives.Bare(directiveId);
        var status = AcknowledgeAnswers.GetValueOrDefault(directiveId, ManagerSyncDirectiveStatus.Acknowledged);
        return Task.FromResult(ManagerSyncResult<ManagerSyncDirective>.Success(directive with { Status = status }, 200));
    }

    public Task<ManagerSyncResult<ManagerSyncDirectiveEventResult>> SendDirectiveEventAsync(ManagerSyncCallContext context, Guid directiveId, ManagerSyncDirectiveEvent directiveEvent, CancellationToken cancellationToken = default)
    {
        if (directiveEvent.NewStatus != ManagerSyncDirectiveStatus.InProgress && CrashOnNextFinalEvent is { } crash)
        {
            CrashOnNextFinalEvent = null;
            Events.Enqueue((directiveId, directiveEvent, false));
            throw crash;
        }

        var fails = EventsFail || (FinalEventsFail && directiveEvent.NewStatus != ManagerSyncDirectiveStatus.InProgress);
        Events.Enqueue((directiveId, directiveEvent, !fails));
        if (fails)
        {
            return Task.FromResult(ManagerSyncResult<ManagerSyncDirectiveEventResult>.Failure(Down));
        }

        var directive = Pending.FirstOrDefault(d => d.Id == directiveId) ?? FakeDirectives.Bare(directiveId);
        return Task.FromResult(ManagerSyncResult<ManagerSyncDirectiveEventResult>.Success(
            new ManagerSyncDirectiveEventResult(Guid.NewGuid(), directive with { Status = directiveEvent.NewStatus }), 201));
    }

    public Task<ManagerSyncResult<ManagerSyncDiscovery>> GetDiscoveryAsync(Uri origin, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<ManagerSyncResult<ManagerSyncTokenResponse>> ExchangeCodeAsync(ManagerSyncCodeExchange request, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<ManagerSyncResult<ManagerSyncTokenResponse>> RefreshTokenAsync(ManagerSyncTokenRefresh request, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<ManagerSyncResult<ManagerSyncInstallation>> RegisterAsync(ManagerSyncCallContext context, ManagerSyncRegistration registration, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<ManagerSyncResult<ManagerSyncInstallation>> GetCurrentInstallationAsync(ManagerSyncCallContext context, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<ManagerSyncResult<ManagerSyncHeartbeatResult>> HeartbeatAsync(ManagerSyncCallContext context, ManagerSyncHeartbeat heartbeat, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<ManagerSyncResult<ManagerSyncMessage>> DisconnectAsync(ManagerSyncCallContext context, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<ManagerSyncResult<ManagerSyncInventoryPage>> GetInventoryAsync(ManagerSyncCallContext context, string entityType, string? cursor, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<ManagerSyncResult<IReadOnlyList<ManagerSyncCursor>>> GetCursorsAsync(ManagerSyncCallContext context, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<ManagerSyncResult<ManagerSyncSession>> CreateSessionAsync(ManagerSyncCallContext context, ManagerSyncSessionRequest request, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<ManagerSyncResult<ManagerSyncBatchResult>> PutBatchAsync(ManagerSyncCallContext context, Guid sessionId, int batchNumber, ManagerSyncBatch batch, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<ManagerSyncResult<ManagerSyncSession>> CompleteSessionAsync(ManagerSyncCallContext context, Guid sessionId, ManagerSyncSessionCompletion completion, CancellationToken cancellationToken = default) => throw new NotSupportedException();
}
