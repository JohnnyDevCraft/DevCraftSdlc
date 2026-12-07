using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DevCraft.Core.Domain.ManagerSync;
using DevCraft.Core.ManagerSync.Api;

namespace DevCraft.Core.ManagerSync;

/// <summary>
/// Cuts outgoing records into batches (TASK-100, Research T5): tombstones first, children before parents (reverse
/// dependency order), then live records parents first (dependency order). A batch holds one entity type, at most
/// <see cref="DefaultMaxRecords"/> records and aims at a <see cref="DefaultTargetBytes"/> <c>records</c> body; a record
/// larger than the target goes alone. Full and Reconciliation sessions get a batch for every type, empty ones included (R25).
/// A probe (<see cref="ManagerOutgoingRecord.Probe"/>) goes alone, after the rest of its type, so a record that still fails
/// cannot fail its siblings' batch (PR #8 review 3, item 1).
/// </summary>
public sealed class ManagerBatchBuilder(int maxRecords = ManagerBatchBuilder.DefaultMaxRecords, int targetBytes = ManagerBatchBuilder.DefaultTargetBytes)
{
    /// <summary>Manager's per-batch record limit.</summary>
    public const int DefaultMaxRecords = 500;

    /// <summary>512 KB, well under nginx's default 1 MB body limit (Research T5).</summary>
    public const int DefaultTargetBytes = 512 * 1024;

    public IReadOnlyList<ManagerBuiltBatch> Build(IReadOnlyList<ManagerOutgoingRecord> records, ManagerSyncType syncType)
    {
        var byType = records.ToLookup(r => r.Ref.EntityType);
        var batches = new List<ManagerBuiltBatch>();
        foreach (var type in ManagerSyncEntityTypes.DependencyOrder.Reverse())
        {
            batches.AddRange(Chunk(type, byType[type].Where(r => r.Deleted).OrderBy(r => r.Revision)));
        }

        foreach (var type in ManagerSyncEntityTypes.DependencyOrder)
        {
            batches.AddRange(Chunk(type, byType[type].Where(r => !r.Deleted && !r.Probe).OrderBy(r => r.Revision)));
            batches.AddRange(byType[type].Where(r => !r.Deleted && r.Probe).OrderBy(r => r.Revision).Select(probe => Create(type, [probe])));
            if (syncType != ManagerSyncType.Incremental && !byType[type].Any())
            {
                batches.Add(Create(type, []));
            }
        }

        return batches;
    }

    /// <summary>Two halves of <paramref name="batch"/>, for bisecting a refused batch (R22).</summary>
    public IReadOnlyList<ManagerBuiltBatch> Split(ManagerBuiltBatch batch)
    {
        if (batch.Records.Count < 2)
        {
            throw new ArgumentException("A batch with fewer than two records cannot be split.", nameof(batch));
        }

        var half = batch.Records.Count / 2;
        return [Create(batch.EntityType, [.. batch.Records.Take(half)]), Create(batch.EntityType, [.. batch.Records.Skip(half)])];
    }

    /// <summary>A batch of exactly <paramref name="records"/>, with its hash over the bytes the client sends.</summary>
    public static ManagerBuiltBatch Create(ManagerSyncEntityType type, IReadOnlyList<ManagerOutgoingRecord> records)
    {
        var wire = new ManagerSyncBatch(ManagerSyncEntityTypes.WireName(type), [.. records.Select(Wire)]);
        var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(wire.Records, ManagerSyncJson.Options));
        return new ManagerBuiltBatch(type, records, wire, Convert.ToHexStringLower(SHA256.HashData(bytes)), bytes.Length);
    }

    private IEnumerable<ManagerBuiltBatch> Chunk(ManagerSyncEntityType type, IEnumerable<ManagerOutgoingRecord> records)
    {
        var current = new List<ManagerOutgoingRecord>();
        var currentBytes = 2;
        foreach (var record in records)
        {
            var size = Encoding.UTF8.GetByteCount(JsonSerializer.Serialize(Wire(record), ManagerSyncJson.Options)) + 1;
            if (current.Count > 0 && (current.Count >= maxRecords || currentBytes + size > targetBytes))
            {
                yield return Create(type, current);
                current = [];
                currentBytes = 2;
            }

            current.Add(record);
            currentBytes += size;
        }

        if (current.Count > 0)
        {
            yield return Create(type, current);
        }
    }

    private static ManagerSyncWireRecord Wire(ManagerOutgoingRecord record) => new(
        record.Ref.SourceId,
        record.Revision,
        record.Deleted,
        record.DeletedAt is { } deletedAt ? new DateTimeOffset(ManagerSyncTime.Utc(deletedAt)) : null,
        record.Deleted ? null : record.Data);
}
