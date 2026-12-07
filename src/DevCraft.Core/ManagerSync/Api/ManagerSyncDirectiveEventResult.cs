using System.Text.Json.Serialization;

namespace DevCraft.Core.ManagerSync.Api;

/// <summary>The <c>events</c> answer (always 201). Its <see cref="Directive"/> omits the target ids; do not rely on them.</summary>
public sealed record ManagerSyncDirectiveEventResult(
    [property: JsonPropertyName("event_id")] Guid EventId,
    [property: JsonPropertyName("directive")] ManagerSyncDirective Directive);
