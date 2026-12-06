namespace DevCraft.Core.ManagerSync;

/// <summary>The outcome of <see cref="ManagerEpochGuard.EnsureAsync"/>: the current epoch and, when it is new, why.</summary>
public sealed record ManagerEpochCheck(Guid Epoch, bool NewEpoch, string? Reason);
