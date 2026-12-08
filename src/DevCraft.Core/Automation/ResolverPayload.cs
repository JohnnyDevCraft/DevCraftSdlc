using System.Text.Json;
using DevCraft.Core.Domain;

namespace DevCraft.Core.Automation;

/// <summary>
/// What a Blocked run (resolver) was started for, kept in <see cref="AgentRun.Payload"/> (WI-133 TASK-010, R3.4): the
/// Block entry, its date and the stage the Feature was blocked from. An unblock that no longer matches changes nothing.
/// </summary>
public sealed record ResolverPayload(Guid BlockEntryId, DateTime? BlockedAt, FeatureStatus OriginalStage)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    /// <summary>The payload, or null for a run started before WI-133 or with any other payload.</summary>
    public static ResolverPayload? FromJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            var payload = JsonSerializer.Deserialize<ResolverPayload>(json, Json);
            return payload is null || payload.BlockEntryId == Guid.Empty ? null : payload;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
