using System.Text.Json.Serialization;

namespace DevCraft.Core.ManagerSync.Api;

/// <summary>A plain <c>{"message": ...}</c> answer, as <c>installations/disconnect</c> returns.</summary>
public sealed record ManagerSyncMessage([property: JsonPropertyName("message")] string? Message);
