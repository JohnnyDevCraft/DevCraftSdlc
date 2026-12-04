using DevCraft.Core.Automation;
using DevCraft.Core.Domain;

namespace DevCraft.Cli.RepoGroups;

/// <summary>
/// One working copy in the UI's words (Beta 12 TASK-043, R4.3): missing or present, assignment, holders, branch and
/// base, ahead and behind, state badges and cleanup errors.
/// </summary>
public static class CopyDetailLines
{
    public static string Label(RepoDetailRow row) =>
        $"{row.FolderName}  {row.ProjectName}  {(row.Missing ? "missing" : Branch(row.Branch, row.Detached))}" +
        $"{(row.Missing ? "" : $"  base {row.BaseBranch ?? "?"}  ahead {row.Ahead} behind {row.Behind}")}" +
        $"{string.Concat(Badges(row).Select(b => $"  [{b}]"))}";

    public static IReadOnlyList<string> Lines(RepoDetailRow row)
    {
        List<string> lines =
        [
            $"{row.FolderName} ({row.Path})",
            $"Project: {row.ProjectName}",
            row.Missing ? "Folder: missing" : "Folder: present",
        ];
        if (!row.Missing)
        {
            lines.Add($"Branch: {Branch(row.Branch, row.Detached)}, base {row.BaseBranch ?? "?"}");
            lines.Add($"Upstream: {row.Upstream ?? "none"}, ahead {row.Ahead}, behind {row.Behind}, unpushed {row.Unpushed}");
            lines.Add(row.Dirty ? $"Uncommitted changes: {row.DirtyCount}" : "Working tree clean");
        }

        lines.Add($"Availability: {row.Availability}{(row.BlockedReason is null ? "" : $" ({row.BlockedReason})")}");
        lines.Add(row.Holders.Count == 0 ? "Holders: none" : "Holders:");
        lines.AddRange(row.Holders.Select(h => "  " + Holder(h)));
        if (row.CleanupStatus != RepoCleanupStatus.None)
        {
            lines.Add($"Cleanup: {row.CleanupStatus}{(row.CleanupAt is { } at ? $" since {at:u}" : "")}");
        }

        if (!string.IsNullOrWhiteSpace(row.CleanupError))
        {
            lines.Add($"Cleanup error: {row.CleanupError}");
        }

        if (!string.IsNullOrWhiteSpace(row.Error))
        {
            lines.Add($"Git state could not be read: {row.Error}");
        }

        return lines;
    }

    public static IReadOnlyList<string> Preview(RepoResetPreview preview)
    {
        List<string> lines =
        [
            $"Reset preview for {preview.Path}",
            $"Branch: {Branch(preview.Branch, preview.Detached)}, base {preview.BaseBranch}",
            $"Uncommitted changes: {preview.DirtyCount}, unpushed commits: {preview.UnpushedCount}, upstream {preview.Upstream ?? "none"} (ahead {preview.Ahead}, behind {preview.Behind})",
            preview.Holders.Count == 0 ? "Holders: none" : "Holders:",
        ];
        lines.AddRange(preview.Holders.Select(h => "  " + Holder(h)));
        if (preview.CleanupStatus != RepoCleanupStatus.None)
        {
            lines.Add($"Cleanup: {preview.CleanupStatus}{(preview.CleanupError is null ? "" : $": {preview.CleanupError}")}");
        }

        lines.AddRange(preview.Effects.Select(e => "Effect: " + e));
        lines.AddRange(preview.Blockers.Select(b => "Blocked: " + b));
        if (!string.IsNullOrWhiteSpace(preview.Error))
        {
            lines.Add($"Git state could not be read: {preview.Error}");
        }

        return lines;
    }

    public static string Holder(CopyHolder holder) =>
        $"{holder.Kind}: WI-{holder.Number} {holder.Title}" +
        $"{(holder.FeatureName is null ? "" : $" / {holder.FeatureName}{(holder.Status is null ? "" : $" ({holder.Status})")}")}" +
        $"{(holder.Branch is null ? "" : $" on {holder.Branch}")}{(holder.IsActive ? " [running]" : "")}";

    private static IEnumerable<string> Badges(RepoDetailRow row)
    {
        if (row.Dirty)
        {
            yield return $"dirty {row.DirtyCount}";
        }

        if (row.Detached)
        {
            yield return "detached";
        }

        if (row.CleanupStatus != RepoCleanupStatus.None)
        {
            yield return $"cleanup {row.CleanupStatus}";
        }

        yield return row.Availability;
        if (row.Holders.Count > 0)
        {
            yield return $"{row.Holders.Count} holder{(row.Holders.Count == 1 ? "" : "s")}";
        }

        if (row.Error is not null)
        {
            yield return "git error";
        }
    }

    private static string Branch(string? branch, bool detached) => detached ? "detached HEAD" : branch ?? "?";
}
