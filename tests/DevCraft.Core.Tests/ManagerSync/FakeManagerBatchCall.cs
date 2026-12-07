using DevCraft.Core.ManagerSync.Api;

namespace DevCraft.Core.Tests.ManagerSync;

/// <summary>One batch upload as <see cref="FakeManagerApi"/> received it, and whether it was answered Processed.</summary>
internal sealed class FakeManagerBatchCall(Guid sessionId, int batchNumber, ManagerSyncBatch batch)
{
    public Guid SessionId { get; } = sessionId;

    public int BatchNumber { get; } = batchNumber;

    public ManagerSyncBatch Batch { get; } = batch;

    public bool Processed { get; set; }

    public bool Contains(Guid sourceId) => Batch.Records.Any(r => r.SourceId == sourceId);
}
