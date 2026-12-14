using System.Text.Json.Serialization;

namespace DevCraft.Core.ManagerSync.Api;

/// <summary>
/// The <c>complete</c> body. <see cref="Status"/> must be Completed, Partial or Failed (the values Manager documents).
/// <see cref="CoverageComplete"/> is sent only as <c>true</c>, and only when <see cref="ManagerCoverageCheck"/> proved that
/// a Completed Full or Reconciliation session covered every record Manager holds live; otherwise the key is omitted
/// (WI-151 TASK-092, R12, R18a).
/// </summary>
public sealed record ManagerSyncSessionCompletion(
    [property: JsonPropertyName("status")] ManagerSyncSessionStatus Status,
    [property: JsonPropertyName("error_message")] string? ErrorMessage = null,
    [property: JsonPropertyName("coverage_complete")] bool? CoverageComplete = null);
