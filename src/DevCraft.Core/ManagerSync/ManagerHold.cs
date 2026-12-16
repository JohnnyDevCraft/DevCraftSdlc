using DevCraft.Core.Domain.ManagerSync;

namespace DevCraft.Core.ManagerSync;

/// <summary>
/// A hold set from a Manager answer (WI-151 R9): its kind, the reason shown to the operator, the parent Manager said it lacks
/// (for <see cref="ManagerHoldKind.Dependency"/>), and whether the hold is retried when a parent is newly acknowledged
/// (a dependency, or a 422 without a reason code, D4).
/// </summary>
public sealed record ManagerHold(ManagerHoldKind Kind, string Reason, ManagerSyncRef? Parent = null, bool RetriesOnParentAck = false);
