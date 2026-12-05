using System.Text.Json.Serialization;

namespace DevCraft.Core.ManagerSync.Api;

/// <summary>Laravel's top-level resource wrapper <c>{"data": ...}</c>.</summary>
internal sealed record ManagerSyncDataEnvelope<T>([property: JsonPropertyName("data")] T? Data);
