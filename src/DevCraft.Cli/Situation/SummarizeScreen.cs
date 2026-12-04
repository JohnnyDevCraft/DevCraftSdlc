using DevCraft.Cli.Menus;
using DevCraft.Core.Api;
using DevCraft.Core.Domain;
using DevCraft.Core.Situation;

namespace DevCraft.Cli.Situation;

/// <summary>
/// Summarize a level of the configured scale (TASK-083): start the run, follow it every 3 seconds until it reports or
/// ends (Esc stops following; the run continues), then re-list that level's summaries on success.
/// </summary>
public sealed class SummarizeScreen(CliSession session, IRunFollowWaiter waiter)
{
    public const string Back = "Back";
    public static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(3);

    public void Run()
    {
        var settings = session.Call(ct => session.Client.GetSettingsAsync(ct));
        if (!settings.IsSuccess)
        {
            session.Report(settings);
            return;
        }

        IReadOnlyList<SummaryType> levels = SummaryLevels.For(settings.Value!.Situation.Scale);
        string choice = session.Console.Select("Summarize which level?", [.. levels.Select(l => l.ToString()), Back]);
        if (!Enum.TryParse(choice, out SummaryType level) || !levels.Contains(level))
        {
            return;
        }

        var started = session.Call(ct => session.Client.SummarizeAsync(level, ct));
        if (!started.IsSuccess)
        {
            // 409 "already running" is a normal answer, shown in the service's words.
            session.Console.WriteStatus(started.Kind == ApiResultKind.Refused && started.Message is { } message
                ? message
                : started.Message ?? $"The summarize request failed ({started.Kind}).");
            return;
        }

        if (started.Value is not { RunId: { } runId } response || response.Nothing)
        {
            session.Console.WriteStatus($"Nothing to summarize: there are no unsummarized records below the {level} level. Records summarized in Version 1 are marked Legacy (v1) and are never summarized again.");
            return;
        }

        session.Console.WriteStatus($"{level} summary started from {response.Sources} record(s). Following the run; press Esc to stop following.");
        AgentRun? run = Follow(runId);
        if (run is null)
        {
            return;
        }

        if (run.Outcome == AgentRunOutcome.Completed)
        {
            session.Console.WriteStatus($"{level} summary run Completed.");
            new SummariesScreen(session, level, waiter).Run();
            return;
        }

        session.Console.WriteStatus($"{level} summary run {(run.Outcome?.ToString() ?? "ended")}: no summary was written and the sources stay eligible.");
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
