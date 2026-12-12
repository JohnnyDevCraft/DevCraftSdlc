using System.Collections.Concurrent;
using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using DevCraft.Core.Logging;
using DevCraft.Core.Workflow.AutoMerge;
using Microsoft.Extensions.Logging;

namespace DevCraft.Core.Automation;

/// <summary>
/// Runs the commands a Build &amp; Test agent submits and records what happened itself (WI-145 R34): the agent chooses the
/// command, never the folder or the result. One command at a time per run; nothing here holds the engine lock.
/// </summary>
public sealed class ValidationCommandRunner(IShellRunner shell, Func<DevCraftDbContext> open, AutomationOptions options, IClock clock, IServiceActivityLog? log = null)
    : IValidationCommands
{
    private sealed class Running
    {
        public CancellationTokenSource Cancel { get; } = new();
        public volatile bool TimedOut;
        public Guid CommandId;
        public Task Done = Task.CompletedTask;
    }

    private readonly ConcurrentDictionary<Guid, Running> _running = new();
    private readonly IServiceActivityLog _log = log ?? NullServiceActivityLog.Instance;

    public bool IsRunning(Guid runId) => _running.ContainsKey(runId);

    public void Cancel(Guid runId, bool timedOut)
    {
        if (_running.TryGetValue(runId, out var running))
        {
            running.TimedOut = timedOut;
            running.Cancel.Cancel();
        }
    }

    public ValidationCommandStart Start(Guid runId, ValidationCommandKind kind, string command)
    {
        var running = new Running();
        if (!_running.TryAdd(runId, running))
        {
            return new ValidationCommandStart(null, "A command of this run is still running. Wait for it, then submit the next one.");
        }

        try
        {
            using var db = open();
            var run = db.AgentRuns.FirstOrDefault(r => r.Id == runId);
            if (Refusal(run) is { } refusal)
            {
                _running.TryRemove(runId, out _);
                return new ValidationCommandStart(null, refusal);
            }

            var folder = ValidationPayload.Of(run!)!.Folder;
            var row = new ValidationCommand { RunId = runId, Kind = kind, Command = command.Trim(), StartedAt = clock.UtcNow };
            var logs = Path.Combine(options.ValidationLogFolder, runId.ToString("N"));
            Directory.CreateDirectory(logs);
            row.LogPath = Path.Combine(logs, $"{row.Id:N}.log");
            db.ValidationCommands.Add(row);
            db.SaveChanges();
            running.CommandId = row.Id;
            running.Done = Task.Run(() => RunAsync(runId, running, row.Id, row.Command, folder, row.LogPath));
            return new ValidationCommandStart(row.Id, null);
        }
        catch
        {
            _running.TryRemove(runId, out _);
            throw;
        }
    }

    /// <summary>Waits until the command ended, at most <paramref name="longest"/>; returns at once for one that is not running.</summary>
    public async Task WaitAsync(Guid runId, Guid commandId, TimeSpan longest, CancellationToken cancellationToken)
    {
        if (longest > TimeSpan.Zero && _running.TryGetValue(runId, out var running) && running.CommandId == commandId)
        {
            await Task.WhenAny(running.Done, Task.Delay(longest, cancellationToken));
        }
    }

    private static string? Refusal(AgentRun? run) => run switch
    {
        null => "No run with that ID.",
        { Kind: not AgentRunKind.BuildTest } => $"Only a Build & Test run submits commands; this is a {run.Kind} run.",
        { Reported: true } or { EndedAt: not null } or { StopRequestedAt: not null } => "This run has ended.",
        _ when ValidationPayload.Of(run) is null => "This run has no validation folder.",
        _ => null,
    };

    private async Task RunAsync(Guid runId, Running running, Guid commandId, string command, string folder, string logFile)
    {
        int? exitCode = null;
        var result = ValidationCommandResult.Exited;
        try
        {
            exitCode = await shell.RunLoggedAsync(command, folder, logFile, running.Cancel.Token);
        }
        catch (OperationCanceledException)
        {
            result = running.TimedOut ? ValidationCommandResult.TimedOut : ValidationCommandResult.Canceled;
        }
        catch (Exception exception)
        {
            result = ValidationCommandResult.Canceled;
            _log.Log(LogLevel.Warning, "AutoMerge", "validation", $"A command of run {runId} could not be run: {exception.Message}", exception);
        }

        try
        {
            await using var db = open();
            if (await db.ValidationCommands.FindAsync(commandId) is { } row)
            {
                (row.EndedAt, row.ExitCode, row.Result) = (clock.UtcNow, exitCode, result);
                await db.SaveChangesAsync();
            }
        }
        catch (Exception exception)
        {
            // The row stays without a result, which never counts as a success.
            _log.Log(LogLevel.Error, "AutoMerge", "validation", $"The result of a command of run {runId} could not be saved: {exception.Message}", exception);
        }
        finally
        {
            _running.TryRemove(runId, out _);
        }
    }
}
