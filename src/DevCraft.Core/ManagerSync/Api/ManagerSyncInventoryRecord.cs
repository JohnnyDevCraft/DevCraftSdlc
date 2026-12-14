using System.Text.Json.Serialization;

namespace DevCraft.Core.ManagerSync.Api;

/// <summary>One entry of Manager's sync inventory: identity, revision, epoch and state, never content (WI-151).</summary>
public sealed record ManagerSyncInventoryRecord(
    [property: JsonPropertyName("source_id")] Guid SourceId,
    [property: JsonPropertyName("source_revision")] long SourceRevision,
    [property: JsonPropertyName("source_epoch")] Guid? SourceEpoch,
    [property: JsonPropertyName("state")] string State)
{
    /// <summary>Manager's state for a row it holds live; anything else (source-deleted, inferred-deleted) is not live.</summary>
    public const string LiveState = "live";

    [JsonIgnore]
    public bool IsLive => string.Equals(State, LiveState, StringComparison.Ordinal);
}
