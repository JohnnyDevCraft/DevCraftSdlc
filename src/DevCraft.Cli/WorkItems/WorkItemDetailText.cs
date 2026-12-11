using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Domain;

namespace DevCraft.Cli.WorkItems;

/// <summary>
/// A Work Item's details as plain lines, in the UI detail page's order: header, status, repo group, waiting state, last
/// error, init failure, Projects, Features (branch, pull request, running), active runs and the long text (Beta 12
/// TASK-037, R3.7).
/// </summary>
public static class WorkItemDetailText
{
    public const string NotAssigned = "Not assigned";
    public const string WaitingForRepoGroup =
        "Waiting for Repo Group: every repository it needs must be on the base branch with a clean working tree.";

    public static IReadOnlyList<string> Lines(WorkItemDetail w)
    {
        List<string> lines = [$"{w.TitleId} {w.Name}", ""];
        var badge = string.IsNullOrWhiteSpace(w.ActiveRunLabel) ? "" : $" [{w.ActiveRunLabel}]";
        lines.Add($"Status: {w.Status}{badge}");
        lines.Add($"System: {w.System}");
        lines.Add($"Automation: {w.AutomationLevel}");
        lines.Add(RepoGroupSummary(w));
        AddIf(lines, "External ID", w.ExternalId);
        AddIf(lines, "External URL", w.ExternalUrl);
        lines.Add($"Created: {w.DateCreated.ToLocalTime():yyyy-MM-dd HH:mm}");
        if (w.DateCompleted is { } completed)
        {
            lines.Add($"Completed: {completed.ToLocalTime():yyyy-MM-dd HH:mm}");
        }

        if (w.WaitingForRepoGroup)
        {
            lines.Add("");
            lines.Add(WaitingForRepoGroup);
            lines.AddRange(w.WaitReasons.Select(r => $"  - {r.Message}"));
        }

        if (!string.IsNullOrWhiteSpace(w.LastError) && !w.LastErrorDismissed)
        {
            lines.Add("");
            lines.Add($"Last error: {w.LastError}");
        }

        if (w.InitFailure is { } failure && !w.InitRunning)
        {
            lines.Add("");
            lines.Add(failure.AuthRequired
                ? "WorkItem Init stopped because the tracker needs you to sign in, which an unattended run cannot do."
                : "WorkItem Init failed.");
        }

        lines.Add("");
        lines.Add("Projects:");
        lines.AddRange(w.Projects.Count == 0
            ? ["  (none)"]
            : w.Projects.Select(p => $"  {p.Name} ({(p.Writes ? WorkItemLinksScreen.Writes : WorkItemLinksScreen.ReferenceOnly)})"));

        lines.Add("");
        lines.Add(MergeRollUp(w) is { } rollUp ? $"Features ({rollUp}):" : "Features:");
        lines.AddRange(w.Features.Count == 0
            ? ["  No features yet. They are created when the Work Item is marked Ready."]
            : w.Features.Select(f => "  " + FeatureLine(w, f)));

        if (w.ActiveRuns.Count > 0)
        {
            lines.Add("");
            lines.Add("Active runs:");
            lines.AddRange(w.ActiveRuns.Select(r =>
                $"  {r.Kind}{(r.FeatureName is null ? "" : $" - {r.FeatureName}")} - started {r.StartedAt.ToLocalTime():yyyy-MM-dd HH:mm}"));
        }

        AddSection(lines, "Description", w.Description);
        AddSection(lines, "Repro steps", w.RepoSteps);
        AddSection(lines, "Acceptance criteria", w.AcceptanceCriteria);
        return lines;
    }

    public static string FeatureLine(WorkItemDetail w, WorkItemFeature f)
    {
        var group = f.RepoGroup ?? (w.WaitingForRepoGroup ? "Waiting" : NotAssigned);
        var running = f.Running ? " [Running]" : "";
        var pr = f.PullRequestUrl is not null ? $" | PR {f.PullRequestUrl}" : f.LocalOnly ? $" | {LocalOnlyLabel}" : "";
        var merged = f.LocalMergeStatus switch
        {
            LocalMergeStatus.Merged => " | Merged",
            LocalMergeStatus.MergedManually => " | Merged manually",
            _ => "",
        };
        return $"{f.Name} | {f.Project} | {f.Status}{running} | {group} | {f.Branch ?? NotAssigned}{pr}{merged}";
    }

    /// <summary>The UI's label for a Feature whose repository has no remote (WI-143 R8.4).</summary>
    public const string LocalOnlyLabel = "Local-only — no PR";

    /// <summary>
    /// "n of m merged" when any Feature is local-only (WI-143 R9.2), as the UI computes it; informational only, since each
    /// Feature merges and completes on its own. Null otherwise.
    /// </summary>
    public static string? MergeRollUp(WorkItemDetail w)
    {
        var features = w.Features.Where(f => f.Status != FeatureStatus.Canceled).ToList();
        if (!features.Any(f => f.LocalOnly))
        {
            return null;
        }

        var merged = features.Count(f => f.LocalMergeStatus is LocalMergeStatus.Merged or LocalMergeStatus.MergedManually || f.Status == FeatureStatus.Complete);
        return $"{merged} of {features.Count} merged";
    }

    /// <summary>The one group every Feature shares, "multiple", or Waiting / Not assigned, as the UI computes it.</summary>
    public static string RepoGroupSummary(WorkItemDetail w)
    {
        var groups = w.Features.Select(f => f.RepoGroup).OfType<string>().Where(g => g.Length > 0).Distinct().ToList();
        return groups.Count switch
        {
            > 1 => "Repo groups: multiple",
            1 => $"Repo group: {groups[0]}",
            _ => $"Repo group: {(w.WaitingForRepoGroup ? "Waiting" : NotAssigned)}",
        };
    }

    private static void AddIf(List<string> lines, string label, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            lines.Add($"{label}: {value}");
        }
    }

    private static void AddSection(List<string> lines, string title, string? text)
    {
        if (!string.IsNullOrWhiteSpace(text))
        {
            lines.Add("");
            lines.Add($"{title}:");
            lines.Add(text);
        }
    }
}
