using DevCraft.Cli.Menus;
using DevCraft.Core.Api;
using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Domain.ManagerSync;
using DevCraft.Core.ManagerSync;

namespace DevCraft.Cli.Settings;

/// <summary>
/// Settings > DevCraft Manager > Held records (WI-151 TASK-105, R19, R20): the held list a page at a time, a pre-filled
/// filter form, and retry of one record, a Project's records or all of them, each confirmed once. Reasons arrive redacted.
/// </summary>
public sealed class ManagerHeldScreen(CliSession session)
{
    public const string NextPage = "Next page";
    public const string FirstPage = "First page";
    public const string FilterChoice = "Filter";
    public const string RetryOne = "Retry one record";
    public const string RetryProject = "Retry a Project's held records";
    public const string RetryAll = "Retry all held records";
    public const string Back = "Back";

    private const int PageSize = 20;

    public void Run()
    {
        var filter = new ManagerHeldQueryRequest(PageSize: PageSize);
        var cursors = new List<string?> { null };
        while (true)
        {
            ApiResult<ManagerHeldPageView> loaded = session.Call(ct => session.Client.GetManagerHeldAsync(filter with { Cursor = cursors[^1] }, ct));
            if (!loaded.IsSuccess || loaded.Value is null)
            {
                session.Report(loaded);
                return;
            }

            ManagerHeldPageView page = loaded.Value;
            session.Console.WriteStatus($"Held records: {(page.Total is { } total ? total.ToString(System.Globalization.CultureInfo.InvariantCulture) : "matching the filter")} (page {cursors.Count})");
            foreach (ManagerHeldItemView item in page.Items)
            {
                session.Console.WriteStatus("  " + Label(item));
            }

            if (page.Items.Count == 0)
            {
                session.Console.WriteStatus("  No held records match.");
            }

            switch (session.Console.Select("Held records", Choices(page, cursors.Count)))
            {
                case NextPage:
                    cursors.Add(page.NextCursor);
                    break;
                case FirstPage:
                    cursors = [null];
                    break;
                case FilterChoice:
                    if (Filter(filter) is { } changed)
                    {
                        filter = changed;
                        cursors = [null];
                    }

                    break;
                case RetryOne:
                    RetryRecord(page);
                    break;
                case RetryProject:
                    RetryProjectRecords(page);
                    break;
                case RetryAll:
                    Retry("Retry all held records?", new ManagerHeldRetryRequest(ManagerHoldRetryScope.All));
                    break;
                default:
                    return;
            }
        }
    }

    /// <summary>What the operator sees for one held record: never document or log content, only names, the reason and the retry state.</summary>
    public static string Label(ManagerHeldItemView item)
    {
        string name = string.IsNullOrWhiteSpace(item.DisplayName) ? item.SourceId.ToString() : item.DisplayName;
        string project = item.ProjectName ?? "no single Project";
        string attempts = item.HoldAttempts == 1 ? "1 attempt" : $"{item.HoldAttempts} attempts";
        string next = item.NextAttemptAt is { } at ? $", next {at.ToLocalTime():g}" : "";
        return $"{item.EntityType} {name} ({project}): {item.Reason} [{item.HoldKind}, {attempts}{next}]";
    }

    private static List<string> Choices(ManagerHeldPageView page, int pageNumber)
    {
        List<string> choices = [];
        if (page.NextCursor is not null)
        {
            choices.Add(NextPage);
        }

        if (pageNumber > 1)
        {
            choices.Add(FirstPage);
        }

        choices.Add(FilterChoice);
        if (page.Items.Count > 0)
        {
            choices.Add(RetryOne);
            if (page.Items.Any(i => i.ProjectId is not null))
            {
                choices.Add(RetryProject);
            }

            choices.Add(RetryAll);
        }

        choices.Add(Back);
        return choices;
    }

    private ManagerHeldQueryRequest? Filter(ManagerHeldQueryRequest current)
    {
        FieldEditResult result = session.Console.EditFields(new FieldEditOptions("Filter held records",
        [
            new FieldEditField("type", $"Entity type (blank for all; {string.Join(", ", Enum.GetNames<ManagerSyncEntityType>())})", current.Type?.ToString() ?? ""),
            new FieldEditField("kind", $"Hold kind (blank for all; {string.Join(", ", Enum.GetNames<ManagerHoldKind>().Where(n => n != nameof(ManagerHoldKind.None)))})", current.Kind?.ToString() ?? ""),
            new FieldEditField("reason", "Reason contains", current.Reason ?? ""),
            new FieldEditField("text", "Name, Project or ID contains", current.Text ?? ""),
        ]));
        if (!result.Saved)
        {
            return null;
        }

        string type = result.Values.GetValueOrDefault("type", "").Trim();
        string kind = result.Values.GetValueOrDefault("kind", "").Trim();
        ManagerSyncEntityType? entityType = null;
        if (type.Length > 0)
        {
            if (!Enum.TryParse<ManagerSyncEntityType>(type, ignoreCase: true, out var parsed) || !Enum.IsDefined(parsed))
            {
                session.Console.WriteStatus($"Unknown entity type {type}; the filter was not changed.");
                return null;
            }

            entityType = parsed;
        }

        ManagerHoldKind? holdKind = null;
        if (kind.Length > 0)
        {
            if (!Enum.TryParse<ManagerHoldKind>(kind, ignoreCase: true, out var parsed) || !Enum.IsDefined(parsed))
            {
                session.Console.WriteStatus($"Unknown hold kind {kind}; the filter was not changed.");
                return null;
            }

            holdKind = parsed;
        }

        return new ManagerHeldQueryRequest(entityType, null, Blank(result.Values.GetValueOrDefault("reason")), holdKind, Blank(result.Values.GetValueOrDefault("text")), null, PageSize);
    }

    private void RetryRecord(ManagerHeldPageView page)
    {
        List<string> labels = DistinctChoiceLabels.Make([.. page.Items.Select(i => (Label(i), i.SourceId.ToString()))], [Back]);
        int chosen = labels.IndexOf(session.Console.Select("Retry which record?", [.. labels, Back]));
        if (chosen >= 0)
        {
            ManagerHeldItemView item = page.Items[chosen];
            Retry($"Retry {item.EntityType} {item.DisplayName ?? item.SourceId.ToString()}?",
                new ManagerHeldRetryRequest(ManagerHoldRetryScope.Record, item.EntityType, item.SourceId));
        }
    }

    private void RetryProjectRecords(ManagerHeldPageView page)
    {
        var projects = page.Items.Where(i => i.ProjectId is not null)
            .GroupBy(i => i.ProjectId!.Value)
            .Select(g => (Id: g.Key, Name: g.First().ProjectName ?? g.Key.ToString()))
            .ToList();
        List<string> labels = DistinctChoiceLabels.Make([.. projects.Select(p => (p.Name, p.Id.ToString()))], [Back]);
        int chosen = labels.IndexOf(session.Console.Select("Retry which Project's held records?", [.. labels, Back]));
        if (chosen >= 0)
        {
            Retry($"Retry every held record of {labels[chosen]}?", new ManagerHeldRetryRequest(ManagerHoldRetryScope.Project, ProjectId: projects[chosen].Id));
        }
    }

    private void Retry(string question, ManagerHeldRetryRequest request)
    {
        if (!session.Confirm(question))
        {
            session.Console.WriteStatus("Nothing was retried.");
            return;
        }

        ApiResult<ManagerActionCountResponse> result = session.Call(ct => session.Client.RetryManagerHeldAsync(request, ct));
        session.Report(result, result.Value is { } done ? $"{done.Changed} held records will be sent in the next sync." : null);
    }

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
