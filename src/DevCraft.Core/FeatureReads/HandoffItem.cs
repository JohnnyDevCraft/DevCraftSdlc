using DevCraft.Core.Domain;

namespace DevCraft.Core.FeatureReads;

/// <summary>
/// An entry the current task must process (WI-8 R6.3): read it in full from <see cref="Path"/>. <see cref="Reason"/> is for
/// display only; <see cref="BeforeBoundary"/> marks an earlier entry added because the boundary is not certain.
/// </summary>
public sealed record HandoffItem(
    Guid Id,
    DateTime? LogDate,
    LogType Type,
    FeatureStatus Status,
    string Author,
    string? Origin,
    int ContentLength,
    string Reason,
    bool AfterRunStart,
    bool BeforeBoundary,
    bool Untrusted,
    string Path);
