using DevCraft.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Core.Automation;

/// <summary>
/// Builds the group detail view (Spec E, Req 21-22). Read-only: availability comes from
/// <see cref="RepoAvailability.Evaluate"/> (never the cloning check) and holders from <see cref="RepoAvailability.Holders"/>,
/// so the view and the allocator agree. Each copy's Git reads are isolated: a failure marks that row only.
/// </summary>
public sealed class RepoGroupDetails(DevCraftDbContext db, IGitInspector git, string baseBranch, ReviewFolders? reviewFolders = null)
{
    private readonly RepoAvailability _availability = new(db, git, baseBranch, reviewFolders: reviewFolders);

    public RepoGroupDetailsView? Build(Guid groupId)
    {
        var group = db.RepoGroups.AsNoTracking().FirstOrDefault(g => g.Id == groupId);
        if (group is null)
        {
            return null;
        }

        var repos = db.Repos.AsNoTracking().Include(r => r.Project).Include(r => r.RepoGroup)
            .Where(r => r.RepoGroupId == groupId)
            .ToList()
            .OrderBy(r => r.Project.Name, StringComparer.OrdinalIgnoreCase).ThenBy(r => r.FolderName, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var holders = _availability.Holders(null).ToLookup(h => h.RepoId);
        var rows = repos.Select(repo => Row(repo, holders[repo.Id].ToList(), group.ForPrs)).ToList();
        var label = group.IsLocked
            ? RepoGroupLock.Label(rows.SelectMany(r => r.Holders).Where(h => h.Kind != CopyHolderKind.Review).Select(h => h.Number))
            : null;
        return new RepoGroupDetailsView(group.Id, group.Name, group.Path, group.ForPrs, group.SortOrder, rows,
            group.IsLocked, group.LockedAt, group.LockNote, label);
    }

    private RepoDetailRow Row(Domain.Repo repo, List<CopyHolder> holders, bool forPrs)
    {
        var path = WorkingCopyAllocator.PathOf(repo);
        GitStatusSummary? status = null;
        string? target = null;
        var unpushed = 0;
        var localOnly = false;
        var missing = repo.Missing;
        string? error = null;
        CopyBlock? block = null;
        try
        {
            if (!Path.IsPathRooted(path) || !git.Exists(path))
            {
                missing = missing || Path.IsPathRooted(path);
            }
            else
            {
                missing = false;
                target = _availability.BaseBranchFor(path);
                status = git.Status(path);
                // A repository with no remote has nothing to push; its branches stay in the copy (WI-143 R7.4). A Git error
                // is shown as an error, never as "local-only" (PR #16 review S2).
                var remotes = git.Remotes(path);
                localOnly = remotes.LocalOnly;
                unpushed = remotes is { Ok: true, LocalOnly: false } ? git.UnpushedCount(path) : 0;
                if (!remotes.Ok)
                {
                    error = remotes.Error;
                }
            }

            block = _availability.Evaluate(repo, repo.Project.Name, repo.RepoGroup?.Name ?? "");
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException or System.ComponentModel.Win32Exception)
        {
            error = exception.Message;
        }

        if (forPrs && block?.Reason is CopyBlockReason.OffBaseBranch or CopyBlockReason.Dirty)
        {
            // Review copies are checked out on pull request branches; only quarantine and missing folders matter there.
            block = null;
        }

        var availability = holders.Any(h => h.Kind == CopyHolderKind.Writes) ? "Held"
            : holders.Any(h => h.Kind == CopyHolderKind.ReadOnly) ? "Reserved"
            : holders.Any(h => h.Kind == CopyHolderKind.Review) ? "Reviewing"
            : block is not null || error is not null ? "Blocked"
            : "Available";
        var reason = availability == "Blocked" ? block?.Message ?? error : null;

        return new RepoDetailRow(repo.Id, repo.ProjectId, repo.Project.Name, repo.FolderName, path, status?.Branch, status?.Detached ?? false,
            target, (status?.DirtyCount ?? 0) > 0, status?.DirtyCount ?? 0, missing, status?.Upstream, status?.Ahead ?? 0, status?.Behind ?? 0,
            unpushed, repo.CleanupStatus, repo.CleanupError, repo.CleanupAt, availability, reason, holders, error, localOnly);
    }
}
