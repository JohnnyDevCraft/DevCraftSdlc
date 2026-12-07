using System.Text;
using System.Text.Json;
using DevCraft.Core.ManagerSync;

namespace DevCraft.Core.Tests.ManagerSync;

/// <summary>
/// TEST-082 (acceptance): nothing outside the allowlist is sent. Phase 8 has no HTTP client yet, so the test builds the
/// body Manager would receive for every pending record (Manager's record envelope around the DTO) from a full first scan.
/// </summary>
public class ManagerExcludedDataTests
{
    [Fact]
    public async Task NothingOutsideAllowlistIsSent()
    {
        using var db = new ManagerSyncDb();
        var tree = ManagerExcludedDataFixture.Seed(db);
        await db.Scanner().ScanAsync();

        var body = await FullUploadBodyAsync(db);

        Assert.DoesNotContain(ManagerExcludedDataFixture.Sentinel, body);
        Assert.All(ManagerExcludedDataFixture.Credentials, secret => Assert.DoesNotContain(secret, body));
        Assert.DoesNotContain("31337", body);
        Assert.Contains(tree.Project.Id.ToString(), body);
        Assert.Contains("\"author_type\":\"ReviewAgent\"", body);
        Assert.Contains("\"author_type\":\"Agent\"", body);
    }

    /// <summary>Every pending record, as <c>{source_id, source_revision, deleted, data}</c> per entity type.</summary>
    private static async Task<string> FullUploadBodyAsync(ManagerSyncDb db)
    {
        var reader = new ManagerSyncReader(ManagerSyncGraph.Mapper());
        await using var context = db.CreateDbContext();
        var body = new StringBuilder();
        foreach (var record in await db.Outbox().PendingAsync())
        {
            var item = await reader.ReadOneAsync(context, record.Ref.EntityType, record.Ref.SourceId);
            var envelope = new Dictionary<string, object?>
            {
                ["entity_type"] = ManagerSyncEntityTypes.WireName(record.Ref.EntityType),
                ["source_id"] = ManagerSyncMapper.Id(record.Ref.SourceId),
                ["source_revision"] = record.Revision,
                ["deleted"] = record.Deleted,
                ["data"] = item is null ? null : JsonSerializer.Deserialize<JsonElement>(ManagerSyncCanonicalJson.Serialize(item.Dto)),
            };
            body.AppendLine(JsonSerializer.Serialize(envelope, ManagerSyncCanonicalJson.Options));
        }

        return body.ToString();
    }
}
