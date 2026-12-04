using DevCraft.Cli.Menus;
using DevCraft.Core.Domain;
using DevCraft.Core.Situation;

namespace DevCraft.Cli.Situation;

/// <summary>
/// Summarize a level of the configured scale (TASK-083): start the run, follow it every 3 seconds until it reports or
/// ends (Esc stops following; the run continues). Returns the level on success so the caller re-lists it in place
/// rather than stacking another summaries screen.
/// </summary>
public sealed class SummarizeScreen(CliSession session, IRunFollowWaiter waiter)
{
    public const string Back = "Back";
    public static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(3);

    public SummaryType? Run()
    {
        var settings = session.Call(ct => session.Client.GetSettingsAsync(ct));
        if (!settings.IsSuccess)
        {
            session.Report(settings);
            return null;
        }

        IReadOnlyList<SummaryType> levels = SummaryLevels.For(settings.Value!.Situation.Scale);
        string choice = session.Console.Select("Summarize which level?", [.. levels.Select(l => l.ToString()), Back]);
        if (!Enum.TryParse(choice, out SummaryType level) || !levels.Contains(level))
        {
            return null;
        }

        var started = session.Call(ct => session.Client.SummarizeAsync(level, ct));
        if (!started.IsSuccess)
        {
            // 409 "already running" is a normal answer, shown in the service's words.
            session.Console.WriteStatus(started.Message ?? $"The summarize request failed ({started.Kind}).");
            return null;
        }

        if (started.Value is not { RunId: { } runId } response || response.Nothing)
        {
            session.Console.WriteStatus($"Nothing to summarize: there are no unsummarized records below the {level} level. Records summarized in Version 1 are marked Legacy (v1) and are never summarized again.");
            return null;
        }

        session.Console.WriteStatus($"{level} summary started from {response.Sources} record(s). Following the run; press Esc to stop following.");
        AgentRun? run = Follow(runId);
        if (run is null)
        {
            return null;
        }

        if (run.Outcome == AgentRunOutcome.Completed)
        {
            session.Console.WriteStatus($"{level} summary run Completed.");
            return level;
        }

        session.Console.WriteStatus($"{level} summary run {(run.Outcome?.ToString() ?? "ended")}: no summary was written and the sources stay eligible.");
        return null;
    }

    /// <summary>Polls until the run reports or ends; null when the operator stopped following or the run is gone.</summary>
    private AgentRun? Follow(Guid runId)
    {
        while (true)
        {
            if (!waiter.Wait(PollInterval))
            {
                session.Console.WriteStatus("Stopped following. The run continues in the service; check Manage Summaries for its status.");
                return null;
            }

            var run = session.Call(ct => session.Client.GetRunAsync(runId, ct));
            if (!run.IsSuccess)
            {
                session.Report(run);
                return null;
            }

            if (run.Value is { } current && (current.Reported || current.EndedAt is not null))
            {
                return current;
            }
        }
    }
}
