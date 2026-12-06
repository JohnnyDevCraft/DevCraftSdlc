using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using DevCraft.Core.Domain.ManagerSync;
using DevCraft.Core.ManagerSync;
using DevCraft.Core.ManagerSync.Api;

namespace DevCraft.Core.Tests.ManagerSync;

/// <summary>TEST-100 (TASK-100, R22, R25): batches follow the contract order and size limits, and the hash is over the bytes sent.</summary>
public class ManagerBatchBuilderTests
{
    private readonly ManagerBatchBuilder _builder = new();

    [Fact]
    public void OrderMatchesContractWithTombstonesFirstInReverse()
    {
        var records = new List<ManagerOutgoingRecord>
        {
            Live(ManagerSyncEntityType.FeatureDocs, 9),
            Live(ManagerSyncEntityType.Projects, 1),
            Tombstone(ManagerSyncEntityType.Projects, 2),
            Live(ManagerSyncEntityType.WorkItems, 3),
            Tombstone(ManagerSyncEntityType.FeatureLogs, 4),
            Live(ManagerSyncEntityType.Repos, 5),
            Tombstone(ManagerSyncEntityType.Repos, 6),
        };

        var batches = _builder.Build(records, ManagerSyncType.Incremental);

        Assert.Equal(
            [
                "feature_logs:deleted", "repos:deleted", "projects:deleted",
                "projects:live", "repos:live", "work_items:live", "feature_docs:live",
            ],
            batches.Select(b => $"{b.Batch.EntityType}:{(b.Records[0].Deleted ? "deleted" : "live")}"));
        Assert.All(batches, b => Assert.All(b.Records, r => Assert.Equal(b.EntityType, r.Ref.EntityType)));
    }

    [Fact]
    public void SplitsAt500Records()
    {
        var records = Enumerable.Range(1, 501).Select(i => Live(ManagerSyncEntityType.WorkItems, i)).ToList();

        var batches = _builder.Build(records, ManagerSyncType.Incremental);

        Assert.Equal([500, 1], batches.Select(b => b.Records.Count));
        Assert.Equal(records.Select(r => r.Revision), batches.SelectMany(b => b.Records).Select(r => r.Revision));
    }

    [Fact]
    public void OversizedRecordGoesAlone()
    {
        var big = Live(ManagerSyncEntityType.FeatureDocs, 2, new string('x', 600 * 1024));
        var records = new List<ManagerOutgoingRecord>
        {
            Live(ManagerSyncEntityType.FeatureDocs, 1, new string('a', 100 * 1024)),
            big,
            Live(ManagerSyncEntityType.FeatureDocs, 3, new string('b', 100 * 1024)),
        };

        var batches = _builder.Build(records, ManagerSyncType.Incremental);

        Assert.Equal([1, 1, 1], batches.Select(b => b.Records.Count));
        Assert.Same(big, batches[1].Records[0]);
        Assert.True(batches[1].Bytes > ManagerBatchBuilder.DefaultTargetBytes);
        Assert.All(batches.Where(b => b.Records[0] != big), b => Assert.True(b.Bytes <= ManagerBatchBuilder.DefaultTargetBytes));
    }

    [Fact]
    public void SmallRecordsShareABatchUpToTheBodyTarget()
    {
        var records = Enumerable.Range(1, 12).Select(i => Live(ManagerSyncEntityType.FeatureDocs, i, new string('d', 100 * 1024))).ToList();

        var batches = _builder.Build(records, ManagerSyncType.Incremental);

        Assert.True(batches.Count is >= 3 and <= 4);
        Assert.All(batches, b => Assert.True(b.Bytes <= ManagerBatchBuilder.DefaultTargetBytes));
        Assert.Equal(12, batches.Sum(b => b.Records.Count));
    }

    [Fact]
    public async Task PayloadHashIsSha256OfTheRecordsBytesSent()
    {
        var batch = _builder.Build([Live(ManagerSyncEntityType.Projects, 7, "naïve ✓ \"quoted\""), Tombstone(ManagerSyncEntityType.Projects, 8)], ManagerSyncType.Incremental)[1];
        var handler = ManagerSyncFakeHandler.Json(HttpStatusCode.OK, """{"batch_number":1,"entity_type":"projects","status":"Processed","record_count":1,"session":null}""");
        var api = new ManagerSyncApi(() => new HttpClient(handler, disposeHandler: false));

        await api.PutBatchAsync(new ManagerSyncCallContext(ManagerSyncWireSamples.Origin, "t", Guid.NewGuid()), Guid.NewGuid(), 1, batch.Batch);

        var body = handler.Last.Body!;
        var recordsStart = body.IndexOf("\"records\":", StringComparison.Ordinal) + "\"records\":".Length;
        var sentRecords = body[recordsStart..^1];
        var expected = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(sentRecords)));
        Assert.Equal(expected, batch.PayloadHash);
        Assert.Equal(expected, JsonNode.Parse(body)!["payload_hash"]!.GetValue<string>());
    }

    [Fact]
    public void FullHasEightBatchesIncludingEmptyOnes()
    {
        var records = new List<ManagerOutgoingRecord> { Live(ManagerSyncEntityType.Projects, 1), Live(ManagerSyncEntityType.Features, 2) };

        var full = _builder.Build(records, ManagerSyncType.Full);
        var reconciliation = _builder.Build([], ManagerSyncType.Reconciliation);
        var incremental = _builder.Build([], ManagerSyncType.Incremental);

        Assert.Equal(ManagerSyncEntityTypes.DependencyOrder.Select(ManagerSyncEntityTypes.WireName), full.Select(b => b.Batch.EntityType));
        Assert.Equal(6, full.Count(b => b.Records.Count == 0));
        Assert.Equal(8, reconciliation.Count);
        Assert.All(reconciliation, b => Assert.Equal("[]", JsonSerializer.Serialize(b.Batch.Records, ManagerSyncJson.Options)));
        Assert.Empty(incremental);
    }

    [Fact]
    public void SplitHalvesABatch()
    {
        var batch = _builder.Build(Enumerable.Range(1, 5).Select(i => Live(ManagerSyncEntityType.Repos, i)).ToList(), ManagerSyncType.Incremental).Single();

        var halves = _builder.Split(batch);

        Assert.Equal([2, 3], halves.Select(h => h.Records.Count));
        Assert.Equal(batch.Records, halves.SelectMany(h => h.Records));
    }

    internal static ManagerOutgoingRecord Live(ManagerSyncEntityType type, long revision, string name = "Record") =>
        new(new ManagerSyncRef(type, Guid.NewGuid()), revision, Deleted: false, DeletedAt: null, new JsonObject { ["name"] = name }, name);

    internal static ManagerOutgoingRecord Tombstone(ManagerSyncEntityType type, long revision) =>
        new(new ManagerSyncRef(type, Guid.NewGuid()), revision, Deleted: true, DeletedAt: new DateTime(2026, 12, 5, 12, 0, 0, DateTimeKind.Utc), Data: null, Name: null);
}
