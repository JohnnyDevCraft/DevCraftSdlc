using DevCraft.Core.Domain;
using DevCraft.Core.Situation;

namespace DevCraft.Cli.Situation;

/// <summary>
/// The latest summarize run of a level (AN-15): <c>GET /api/runs</c> filtered client side to Summary runs whose payload
/// names the level, described with its start, end and outcome, or "No recent run".
/// </summary>
public static class LatestSummaryRun
{
    public const string None = "No recent run";

    public static AgentRun? Of(IEnumerable<AgentRun> runs, SummaryType level) =>
        runs.Where(r => r.Kind == AgentRunKind.Summary && SummaryRunPayload.FromJson(r.Payload)?.Level == level)
            .OrderByDescending(r => r.StartedAt)
            .FirstOrDefault();

    public static string Describe(AgentRun? run)
    {
        if (run is null)
        {
            return None;
        }

        string outcome = run.Outcome?.ToString() ?? (run.EndedAt is null ? "running" : "ended");
        string ended = run.EndedAt is { } end ? $", ended {SituationDates.Minute(end)}" : "";
        return $"started {SituationDates.Minute(run.StartedAt)}{ended}, {outcome}";
    }
}
