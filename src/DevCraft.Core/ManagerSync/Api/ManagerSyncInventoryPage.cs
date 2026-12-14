using System.Text.Json;
using System.Text.Json.Serialization;

namespace DevCraft.Core.ManagerSync.Api;

/// <summary>
/// One page of <c>GET /api/v1/sync/inventory</c> (WI-151): its records and the keyset cursor for the next page, null on the
/// last page.
/// </summary>
public sealed record ManagerSyncInventoryPage(IReadOnlyList<ManagerSyncInventoryRecord> Records, string? NextCursor)
{
    /// <summary>Reads Laravel's <c>{"data": [...], "meta": {"next_cursor": ...}}</c>.</summary>
    public static ManagerSyncInventoryPage? Read(string body) =>
        JsonSerializer.Deserialize<Envelope>(body, ManagerSyncJson.Options) is { } envelope
            ? new ManagerSyncInventoryPage(envelope.Data ?? [], envelope.Meta?.NextCursor)
            : null;

    private sealed record Envelope(
        [property: JsonPropertyName("data")] List<ManagerSyncInventoryRecord>? Data,
        [property: JsonPropertyName("meta")] Meta? Meta);

    private sealed record Meta([property: JsonPropertyName("next_cursor")] string? NextCursor);
}
