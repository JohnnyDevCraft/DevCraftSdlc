using System.Globalization;
using DevCraft.Cli.Menus;
using DevCraft.Cli.Navigation;
using DevCraft.Core.Api;
using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Logging;

namespace DevCraft.Cli.Settings;

/// <summary>
/// Settings > Service Log (TASK-092, R8.4), like the UI's service log viewer: one log date at a time (newest first),
/// exact level, contains text, sort and direction, paging up to 500 entries a page, and a detail view per entry.
/// </summary>
public sealed class ServiceLogBrowser(CliSession session)
{
    public const string NextPage = "page:next";
    public const string PreviousPage = "page:previous";
    public const string ChangeDate = "page:date";

    public static readonly IReadOnlyList<string> Levels = ["Trace", "Debug", "Information", "Warning", "Error", "Critical"];
    private static readonly string[] Sorts = ["start", "end", "level"];

    public void Run()
    {
        ApiResult<List<string>> dates = session.Call(ct => session.Client.GetServiceLogDatesAsync(ct));
        if (!dates.IsSuccess)
        {
            session.Report(dates);
            return;
        }

        List<string> available = [.. (dates.Value ?? []).OrderDescending()];
        if (available.Count == 0)
        {
            session.Console.WriteStatus("No service log files yet.");
            return;
        }

        ServiceLogFilter filter = new(Date: session.Console.Select("Service log date", available));
        while (true)
        {
            ApiResult<ServiceLogPage> page = session.Call(ct => session.Client.GetServiceLogAsync(filter, ct));
            if (!page.IsSuccess || page.Value is null)
            {
                session.Report(page);
                return;
            }

            int pageSize = Math.Clamp(filter.PageSize, 1, ServiceLogFilter.MaxPageSize);
            int pages = Math.Max(1, (page.Value.Total + pageSize - 1) / pageSize);
            NavigationResult choice = session.Console.NavigateList(new NavigationListOptions(
                $"Service log {filter.Date} - page {filter.Page} of {pages}, {page.Value.Total} {(page.Value.Total == 1 ? "entry" : "entries")}",
                Rows(page.Value, filter, pages),
                [Describe(filter)],
                "Arrows move, Enter opens, / filters, t reverses the order, r refreshes, Esc back"));

            switch (choice.Intent)
            {
                case NavigationIntent.Back:
                    return;
                case NavigationIntent.Filter:
                    filter = EditFilter(filter);
                    break;
                case NavigationIntent.Toggle:
                    filter = filter with { Desc = !filter.Desc, Page = 1 };
                    break;
                case NavigationIntent.Open when choice.ItemId == NextPage:
                    filter = filter with { Page = Math.Min(pages, filter.Page + 1) };
                    break;
                case NavigationIntent.Open when choice.ItemId == PreviousPage:
                    filter = filter with { Page = Math.Max(1, filter.Page - 1) };
                    break;
                case NavigationIntent.Open when choice.ItemId == ChangeDate:
                    filter = filter with { Date = session.Console.Select("Service log date", available), Page = 1 };
                    break;
                case NavigationIntent.Open:
                    if (page.Value.Items.FirstOrDefault(e => e.Id.ToString() == choice.ItemId) is { } entry)
                    {
                        ShowDetail(entry);
                    }

                    break;
            }
        }
    }

    private static List<NavigationItem> Rows(ServiceLogPage page, ServiceLogFilter filter, int pages)
    {
        List<NavigationItem> rows = [.. page.Items.Select(e => new NavigationItem(e.Id.ToString(),
            $"{Time(e.Start)}  {e.Level,-11}  {e.Category} · {e.Action}  {FirstLine(e.Message)}"))];
        if (filter.Page > 1)
        {
            rows.Add(new NavigationItem(PreviousPage, "< Previous page"));
        }

        if (filter.Page < pages)
        {
            rows.Add(new NavigationItem(NextPage, "> Next page"));
        }

        rows.Add(new NavigationItem(ChangeDate, $"Change date (now {filter.Date})"));
        return rows;
    }

    private ServiceLogFilter EditFilter(ServiceLogFilter filter)
    {
        Dictionary<string, string> values = new()
        {
            ["level"] = filter.Level ?? "",
            ["contains"] = filter.Contains ?? "",
            ["sort"] = filter.Sort ?? "",
            ["desc"] = filter.Desc ? "yes" : "no",
            ["pageSize"] = filter.PageSize.ToString(CultureInfo.InvariantCulture),
        };
        while (true)
        {
            FieldEditResult result = session.Console.EditFields(new FieldEditOptions("Service log filter",
            [
                new("level", $"Level, exact ({string.Join(", ", Levels)}; empty: all)", values["level"]),
                new("contains", "Contains (message, command, output; empty: any)", values["contains"]),
                new("sort", "Sort by (start, end or level; empty: start)", values["sort"]),
                new("desc", "Newest or highest first (yes or no)", values["desc"]),
                new("pageSize", $"Page size (1 to {ServiceLogFilter.MaxPageSize})", values["pageSize"]),
            ]));
            if (!result.Saved)
            {
                return filter;
            }

            foreach ((string key, string value) in result.Values)
            {
                values[key] = value.Trim();
            }

            List<string> errors = [];
            string? level = values["level"].Length == 0 ? null : Levels.FirstOrDefault(l => string.Equals(l, values["level"], StringComparison.OrdinalIgnoreCase));
            if (values["level"].Length > 0 && level is null)
            {
                errors.Add($"Level must be one of {string.Join(", ", Levels)}, or empty for all.");
            }

            string? sort = values["sort"].Length == 0 ? null : Sorts.FirstOrDefault(s => string.Equals(s, values["sort"], StringComparison.OrdinalIgnoreCase));
            if (values["sort"].Length > 0 && sort is null)
            {
                errors.Add("Sort must be start, end or level.");
            }

            bool? desc = values["desc"].ToLowerInvariant() switch
            {
                "yes" or "y" or "true" => true,
                "no" or "n" or "false" => false,
                _ => null,
            };
            if (desc is null)
            {
                errors.Add("Newest or highest first must be yes or no.");
            }

            if (!int.TryParse(values["pageSize"], NumberStyles.Integer, CultureInfo.InvariantCulture, out int pageSize) || pageSize < 1)
            {
                errors.Add($"Page size must be a whole number from 1 to {ServiceLogFilter.MaxPageSize}.");
            }

            if (errors.Count > 0)
            {
                session.Console.WriteStatus(string.Join(Environment.NewLine, errors));
                continue;
            }

            if (pageSize > ServiceLogFilter.MaxPageSize)
            {
                session.Console.WriteStatus($"The page size is capped at {ServiceLogFilter.MaxPageSize}.");
                pageSize = ServiceLogFilter.MaxPageSize;
            }

            string contains = values["contains"];
            return filter with { Level = level, Contains = contains.Length == 0 ? null : contains, Sort = sort, Desc = desc!.Value, PageSize = pageSize, Page = 1 };
        }
    }

    private void ShowDetail(ServiceLogEntry entry)
    {
        IConsoleInteraction console = session.Console;
        console.WriteStatus($"{entry.Level} · {entry.Category} · {entry.Action}");
        console.WriteStatus($"Start: {Stamp(entry.Start)}{(entry.End is { } end ? $" · End: {Stamp(end)}" : "")}");
        console.WriteStatus(entry.Message);
        if (entry.RelatedIds is { Count: > 0 } related)
        {
            console.WriteStatus("Related: " + string.Join(", ", related.Select(p => $"{p.Key}={p.Value}")));
        }

        if (entry.Agent is { } agent)
        {
            console.WriteStatus($"Exit code: {(agent.ExitCode?.ToString(CultureInfo.InvariantCulture) ?? "(none)")}{(agent.TimedOut ? " (timed out)" : "")}");
            console.WriteStatus($"Shell: {agent.Shell}");
            console.WriteStatus($"Command: {agent.Command}");
            if (!string.IsNullOrWhiteSpace(agent.ResolvedPath))
            {
                console.WriteStatus($"Resolved path: {agent.ResolvedPath}");
            }

            console.WriteStatus($"Working directory: {agent.WorkingDirectory}");
            console.WriteStatus($"Agent PATH: {(string.IsNullOrWhiteSpace(agent.ChildPath) ? "(not captured)" : agent.ChildPath)}");
            if (!string.IsNullOrWhiteSpace(agent.RunLog))
            {
                console.WriteStatus($"Run log: {agent.RunLog}");
            }

            console.WriteStatus("Output:");
            console.WriteStatus(string.IsNullOrEmpty(agent.Output) ? "(no output)" : agent.Output);
        }

        if (!string.IsNullOrWhiteSpace(entry.Exception))
        {
            console.WriteStatus("Exception:");
            console.WriteStatus(entry.Exception);
        }

        console.WaitForEnter("Press Enter to return to the log");
    }

    private static string Describe(ServiceLogFilter filter) =>
        $"Level: {filter.Level ?? "all"} · Contains: {filter.Contains ?? "(any)"} · Sort: {filter.Sort ?? "start"} {(filter.Desc ? "descending" : "ascending")} · Page size: {filter.PageSize}";

    private static string Time(DateTime value) => value.ToLocalTime().ToString("HH:mm:ss", CultureInfo.InvariantCulture);

    private static string Stamp(DateTime value) => value.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);

    private static string FirstLine(string text)
    {
        int end = text.IndexOfAny(['\r', '\n']);
        return end < 0 ? text : text[..end];
    }
}
