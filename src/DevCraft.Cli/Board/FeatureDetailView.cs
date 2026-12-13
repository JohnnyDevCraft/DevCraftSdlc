using System.Globalization;
using System.Text;
using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Automation;
using DevCraft.Core.Domain;
using DevCraft.Core.Workflow;

namespace DevCraft.Cli.Board;

/// <summary>
/// The text of a Feature's detail page (Beta 12 TASK-023, R2.4): status, project, work item, repo group, branch,
/// working copy, pull request, description, runs, history, comments, documents and attachments.
/// </summary>
public static class FeatureDetailView
{
    /// <summary>
    /// " · iteration N" and the resolution (WI-132 TASK-136): resolved entries name who resolved them and the note;
    /// unresolved Comments and Blocks say so, because the next agent must handle them.
    /// </summary>
    public static string State(FeatureLogView log)
    {
        List<string> parts = [];
        if (log.Iteration is { } iteration)
        {
            parts.Add($"iteration {iteration}");
        }

        if (log.ResolvedAt is not null)
        {
            parts.Add(string.IsNullOrWhiteSpace(log.ResolutionNote) ? $"resolved by {log.ResolvedBy}" : $"resolved by {log.ResolvedBy}: {FirstLine(log.ResolutionNote)}");
        }
        else if (log.Type is LogType.Comment or LogType.Block)
        {
            parts.Add("unresolved");
        }

        return parts.Count == 0 ? "" : " · " + string.Join(" · ", parts);
    }

    public static string Render(FeatureDetailResponse detail)
    {
        FeatureCard card = detail.Card;
        StringBuilder text = new();
        text.AppendLine($"Feature: {card.Name}");
        text.AppendLine($"Status: {card.Status}");
        text.AppendLine($"Project: {card.Project.Name}");
        text.AppendLine($"Work item: {card.WorkItem.TitleId} {card.WorkItem.Name} (automation {card.WorkItem.AutomationLevel})");
        text.AppendLine($"Repo group: {card.RepoGroup ?? (detail.WaitingForRepoGroup ? "Waiting for repo group" : "Not assigned")}");
        text.AppendLine($"Branch: {card.Branch ?? "Not assigned"}");
        text.AppendLine($"Working copy: {card.WorkingCopy ?? "None"}");
        text.AppendLine($"Pull request: {card.PullRequestUrl ?? (card.LocalOnly ? WorkItems.WorkItemDetailText.LocalOnlyLabel : "None")}");
        List<string> badges = BoardScreen.Badges(card);
        if (badges.Count > 0)
        {
            text.AppendLine($"Badges: {string.Join(", ", badges)}");
        }

        if (card.BlockedReason is { } reason)
        {
            text.AppendLine($"Next: {BlockedState.Action(reason)}");
        }

        if (card.AutoMerge is { } merge)
        {
            text.AppendLine($"Automatic merge: {merge.State}");
            foreach (AutoMergeReasonView mergeReason in detail.AutoMergeReasons ?? [])
            {
                text.AppendLine($"  - {mergeReason.Text}");
            }
        }

        if (detail.Validation is { } validation)
        {
            foreach (string line in ValidationLines.Of(validation))
            {
                text.AppendLine(line);
            }
        }

        if (!string.IsNullOrWhiteSpace(detail.Description))
        {
            text.AppendLine();
            text.AppendLine("Description:");
            text.AppendLine(detail.Description.TrimEnd());
        }

        text.AppendLine();
        text.AppendLine("Runs:");
        if (detail.Runs.Count == 0)
        {
            text.AppendLine("  No runs yet.");
        }

        foreach (AgentRun run in detail.Runs)
        {
            string outcome = run.Outcome?.ToString() ?? (run.EndedAt is null ? "Running" : "Ended");
            string status = run.Status is null ? "" : $" · {run.Status}";
            text.AppendLine($"  {run.Kind}{status} · {Date(run.StartedAt)} · {outcome}");
        }

        List<FeatureLogView> history = detail.Logs.Where(l => l.Type != LogType.Comment).ToList();
        text.AppendLine();
        text.AppendLine("History:");
        if (history.Count == 0)
        {
            text.AppendLine("  No history yet.");
        }

        foreach (FeatureLogView log in history)
        {
            text.AppendLine($"  {Date(log.LogDate)} {log.Author} [{log.Type}] [{log.Status}]{State(log)} {FirstLine(RemoteInstructionText.Unwrap(log.Content))}");
        }

        List<FeatureLogView> comments = detail.Logs.Where(l => l.Type == LogType.Comment).ToList();
        text.AppendLine();
        text.AppendLine("Comments:");
        if (comments.Count == 0)
        {
            text.AppendLine("  No comments yet.");
        }

        foreach (FeatureLogView log in comments)
        {
            text.AppendLine($"  {Date(log.LogDate)} {log.Author} [{log.Status}]{State(log)}");
            foreach (string line in (RemoteInstructionText.Unwrap(log.Content) ?? "").ReplaceLineEndings("\n").Split('\n'))
            {
                text.AppendLine($"    {line}");
            }
        }

        text.AppendLine();
        text.AppendLine("Documents:");
        foreach (FileType type in FeatureDocuments.Types)
        {
            string? contents = detail.Docs.FirstOrDefault(d => d.Type == type)?.Contents;
            string size = string.IsNullOrEmpty(contents) ? "empty" : $"{contents.ReplaceLineEndings("\n").Split('\n').Length} lines";
            string access = FeatureDocuments.ReadOnly.Contains(type) ? ", read-only" : "";
            text.AppendLine($"  {FeatureDocuments.Label(type)} ({size}{access})");
        }

        List<FeatureDocView> attachments = Attachments(detail);
        text.AppendLine();
        text.AppendLine("Attachments:");
        if (attachments.Count == 0)
        {
            text.AppendLine("  None.");
        }

        foreach (FeatureDocView attachment in attachments)
        {
            text.AppendLine($"  {attachment.FileName ?? "Attachment"} (read-only)");
        }

        return text.ToString().TrimEnd();
    }

    public static List<FeatureDocView> Attachments(FeatureDetailResponse detail) =>
        detail.Docs.Where(d => d.Type == FileType.Attachment).ToList();

    private static string Date(DateTime? value) =>
        value is { } date ? date.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) : "";

    private static string FirstLine(string? content)
    {
        string line = (content ?? "").ReplaceLineEndings("\n").Split('\n')[0].Trim();
        return line.Length > 120 ? line[..117] + "..." : line;
    }
}
