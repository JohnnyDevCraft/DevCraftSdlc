using DevCraft.Core.Domain;

namespace DevCraft.Core.Automation;

/// <summary>
/// One working copy as the group detail view shows it (Req 21): live Git state next to the stored assignment, cleanup
/// state, availability as the allocator sees it, and every holder. <see cref="Availability"/> is Available, Held,
/// Reserved, Reviewing or Blocked (with <see cref="BlockedReason"/>). <see cref="Error"/> is set when this copy's Git
/// state could not be read; the other rows are unaffected.
/// </summary>
public sealed record RepoDetailRow(
    Guid RepoId,
    Guid ProjectId,
    string ProjectName,
    string FolderName,
    string Path,
    string? Branch,
    bool Detached,
    string? BaseBranch,
    bool Dirty,
    int DirtyCount,
    bool Missing,
    string? Upstream,
    int Ahead,
    int Behind,
    int Unpushed,
    RepoCleanupStatus CleanupStatus,
    string? CleanupError,
    DateTime? CleanupAt,
    string Availability,
    string? BlockedReason,
    IReadOnlyList<CopyHolder> Holders,
    string? Error,
    bool LocalOnly = false);
