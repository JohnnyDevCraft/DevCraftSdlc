using DevCraft.Core.Domain.ManagerSync;
using DevCraft.Core.ManagerSync.Api;

namespace DevCraft.Core.ManagerSync;

/// <summary>
/// A batch as built for one entity type: the records it carries, the wire batch, the <c>payload_hash</c> the client
/// sends (SHA-256 of the serialized <c>records</c> bytes) and the size of those bytes.
/// </summary>
public sealed record ManagerBuiltBatch(
    ManagerSyncEntityType EntityType,
    IReadOnlyList<ManagerOutgoingRecord> Records,
    ManagerSyncBatch Batch,
    string PayloadHash,
    int Bytes);
