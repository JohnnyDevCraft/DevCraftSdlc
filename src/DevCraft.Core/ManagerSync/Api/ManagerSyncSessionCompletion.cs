using System.Text.Json.Serialization;

namespace DevCraft.Core.ManagerSync.Api;

/// <summary>The <c>complete</c> body. <see cref="Status"/> must be Completed, Partial or Failed (the values Manager documents).</summary>
public sealed record ManagerSyncSessionCompletion(
    [property: JsonPropertyName("status")] ManagerSyncSessionStatus Status,
    [property: JsonPropertyName("error_message")] string? ErrorMessage = null);
