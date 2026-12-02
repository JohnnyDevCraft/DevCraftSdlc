using DevCraft.Core.Domain;

namespace DevCraft.Core.Automation;

/// <summary>
/// What Reset Repository would do to one working copy (Req 15): its live Git state, who holds it, what stops the reset
/// (<see cref="Blockers"/>, each with a recovery step) and what the reset would do to held work (<see cref="Effects"/>).
/// <see cref="Error"/> is set when the live Git state could not be read.
/// </summary>
public sealed record RepoResetPreview(
    Guid RepoId,
    string Path,
    string? Branch,
    bool Detached,
    string BaseBranch,
    int DirtyCount,
    int UnpushedCount,
    string? Upstream,
    int Ahead,
    int Behind,
    RepoCleanupStatus CleanupStatus,
    string? CleanupError,
    IReadOnlyList<CopyHolder> Holders,
    IReadOnlyList<string> Blockers,
    IReadOnlyList<string> Effects,
    string? Error);
