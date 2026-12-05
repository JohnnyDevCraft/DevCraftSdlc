using System.Text.Json.Serialization;

namespace DevCraft.Core.ManagerSync;

/// <summary>The contents of <c>manager-sync.marker</c>: the database epoch and the highest revision handed out (D6).</summary>
public sealed record ManagerEpochMarker(
    [property: JsonPropertyName("epoch")] Guid Epoch,
    [property: JsonPropertyName("revision")] long Revision);
