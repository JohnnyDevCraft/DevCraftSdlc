using DevCraft.Core.Domain.ManagerSync;

namespace DevCraft.Core.Api.Contracts;

/// <summary>
/// <c>GET /api/manager/status</c>: stored values only, read without calling Manager (R6). Never carries tokens,
/// authorization codes or PKCE verifiers. <see cref="Account"/> is null until the Manager contract exposes it.
/// <see cref="HeldRecords"/> lists at most 50 records; <see cref="HeldRecordCount"/> is the total.
/// <see cref="LastError"/> is redacted (R18). Remote directives run only when both <see cref="DirectivesEnabled"/>
/// (local opt-in) and <see cref="ServerDirectivesEnabled"/> (Manager's flag) are on (R7, R26).
/// <see cref="IsCustomOrigin"/> is true when the effective origin is not the default DevCraft Manager, so clients can
/// always show where the data goes (security review finding 2). <see cref="LastCycleOutcome"/> tells a Partial cycle
/// (something held, paused or unprocessed) from a Complete one and from a failure, with a short redacted reason;
/// <see cref="ExcludedRecordCount"/> counts records kept on this machine (WI-151 TASK-101). The full held list is
/// <c>GET /api/manager/held</c>.
/// </summary>
public sealed record ManagerStatusView(
    ManagerSyncConnectionStatus Status,
    string? Account,
    string InstallationName,
    Guid InstallationKey,
    string EffectiveOrigin,
    bool UseDefaultOrigin,
    DateTime? LastPushAt,
    DateTime? LastPullAt,
    DateTime? NextAttemptAt,
    int PendingDirectiveCount,
    IReadOnlyList<ManagerHeldRecordView> HeldRecords,
    int HeldRecordCount,
    string? LastError,
    DateTime? LastErrorAt,
    IReadOnlyList<string> Capabilities,
    string? CapabilityWarning,
    bool DirectivesEnabled,
    bool ServerDirectivesEnabled,
    bool IsCustomOrigin = false,
    ManagerCycleOutcome LastCycleOutcome = ManagerCycleOutcome.None,
    DateTime? LastCycleAt = null,
    string? LastCycleReason = null,
    int ExcludedRecordCount = 0);
