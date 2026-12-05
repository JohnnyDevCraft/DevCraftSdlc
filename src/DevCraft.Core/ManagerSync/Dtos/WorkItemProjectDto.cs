using System.Text.Json.Serialization;

namespace DevCraft.Core.ManagerSync.Dtos;

/// <summary>What Manager receives for a Work Item's Project link (Research T7).</summary>
public sealed record WorkItemProjectDto(
    [property: JsonPropertyName("work_item_source_id")] string WorkItemSourceId,
    [property: JsonPropertyName("project_source_id")] string ProjectSourceId,
    [property: JsonPropertyName("writes")] bool Writes,
    [property: JsonPropertyName("added_by")] string AddedBy,
    [property: JsonPropertyName("changed_by_agent")] bool ChangedByAgent);
