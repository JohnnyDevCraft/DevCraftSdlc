using DevCraft.Cli.Menus;
using DevCraft.Cli.Navigation;
using DevCraft.Core.Api;
using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Automation;

namespace DevCraft.Cli.RepoGroups;

/// <summary>
/// A Repo Group's working copies with their live state, plus Reset Repository, Retry cleanup and Update from remote on
/// one copy (Beta 12 TASK-043, TASK-044, TASK-048, R4.3 to R4.6). There is no "update all".
/// </summary>
public sealed class RepoGroupDetailScreen(CliSession session)
{
    public const string Reset = "Reset Repository";
    public const string RetryCleanup = "Retry Cleanup";
    public const string Update = "Update from Remote";
    public const string OpenInVsCode = "Open in VS Code";
    public const string OpenInTerminal = "Open in Terminal";
    public const string Back = "Back";

    public void Run(Guid groupId)
    {
        while (true)
        {
            var details = session.Call(ct => session.Client.GetRepoGroupDetailsAsync(groupId, ct));
            if (!details.IsSuccess || details.Value is null)
            {
                session.Report(details);
                return;
            }

            RepoGroupDetailsView view = details.Value;
            NavigationResult choice = session.Console.NavigateList(new NavigationListOptions(
                $"{view.Name}  {view.Path}{(view.ForPrs ? "  [For PRs]" : "")}{LockLine(view)}",
                view.Repos.Select(r => new NavigationItem(r.RepoId.ToString(), CopyDetailLines.Label(r))).ToList(),
                ["Open a copy for its holders, cleanup state, Reset, Retry cleanup and Update from remote."]));
            switch (choice.Intent)
            {
                case NavigationIntent.Back:
                    return;
                case NavigationIntent.Open when view.Repos.FirstOrDefault(r => r.RepoId.ToString() == choice.ItemId) is { } row:
                    Copy(row);
                    break;
            }
        }
    }

    private void Copy(RepoDetailRow row)
    {
        foreach (string line in CopyDetailLines.Lines(row))
        {
            session.Console.WriteStatus(line);
        }

        switch (session.Console.Select(row.FolderName, [OpenInVsCode, OpenInTerminal, Reset, RetryCleanup, Update, Back]))
        {
            case OpenInVsCode:
                new Board.FeatureLauncher(session).LaunchRepo(row.RepoId, Core.Launching.LaunchTarget.VsCode);
                break;
            case OpenInTerminal:
                new Board.FeatureLauncher(session).LaunchRepo(row.RepoId, Core.Launching.LaunchTarget.Terminal);
                break;
            case Reset:
                ResetCopy(row.RepoId);
                break;
            case RetryCleanup:
                Retry(row);
                break;
            case Update:
                UpdateFromRemote(row);
                break;
        }
    }

    /// <summary>The lock state, apart from each copy's availability (WI-143 R4.4).</summary>
    private static string LockLine(RepoGroupDetailsView view) =>
        !view.Locked ? "" : $"  [{view.LockLabel ?? "Locked"}{(string.IsNullOrWhiteSpace(view.LockNote) ? "" : ": " + view.LockNote)}]";

    /// <summary>
    /// Preview, confirm, then reset with the Writes holders the operator saw. When the holders changed meanwhile the
    /// service answers with a warning; the CLI previews again and asks again (TASK-044).
    /// </summary>
    private void ResetCopy(Guid repoId)
    {
        while (true)
        {
            var preview = session.Call(ct => session.Client.GetRepoResetPreviewAsync(repoId, ct));
            if (!preview.IsSuccess || preview.Value is null)
            {
                session.Report(preview);
                return;
            }

            RepoResetPreview p = preview.Value;
            foreach (string line in CopyDetailLines.Preview(p))
            {
                session.Console.WriteStatus(line);
            }

            if (p.Blockers.Count > 0)
            {
                session.Console.WriteStatus("Reset Repository is not possible until the blockers above are resolved; nothing was changed.");
                return;
            }

            string effects = p.Effects.Count == 0 ? "No Feature holds it." : string.Join(" ", p.Effects);
            if (!session.Confirm($"Reset {p.Path} to {p.BaseBranch}? {effects}"))
            {
                session.Console.WriteStatus("Cancelled; nothing was changed.");
                return;
            }

            Guid[] expected = p.Holders.Where(h => h.Kind == CopyHolderKind.Writes && h.FeatureId is not null)
                .Select(h => h.FeatureId!.Value).ToArray();
            var result = session.Console.RunStatus($"Resetting {p.Path}...",
                () => session.Call(ct => session.Client.ResetRepoAsync(repoId, new RepoResetRequest(true, expected), ct)));
            if (result.Kind == ApiResultKind.NeedsConfirmation)
            {
                session.Console.WriteStatus(result.Message ?? "The holders changed since the preview.");
                continue;
            }

            session.Report(result, $"{p.Path} was reset to {p.BaseBranch}.");
            return;
        }
    }

    /// <summary>Refused here while the copy has holders, as the UI does; Reset Repository shows the affected work.</summary>
    private void Retry(RepoDetailRow row)
    {
        if (row.Holders.Count > 0)
        {
            session.Console.WriteStatus(
                $"The copy is held by {string.Join(", ", row.Holders.Select(CopyDetailLines.Holder))}; use Reset Repository, which shows the affected work.");
            return;
        }

        var result = session.Console.RunStatus($"Retrying cleanup of {row.Path}...",
            () => session.Call(ct => session.Client.RetryRepoCleanupAsync(row.RepoId, ct)));
        session.Report(result, $"Cleanup of {row.Path} finished.");
    }

    private void UpdateFromRemote(RepoDetailRow row)
    {
        var result = session.Console.RunStatus($"Updating {row.Path} from remote (waiting for the DevCraft service)...",
            () => session.Call(ct => session.Client.UpdateRepoFromRemoteAsync(row.RepoId, ct)));
        session.Report(result, $"{row.Path} was updated from remote.");
    }
}
