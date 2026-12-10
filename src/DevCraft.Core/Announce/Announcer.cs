using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using DevCraft.Core.Logging;
using DevCraft.Core.Speech;
using DevCraft.Core.Workflow;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace DevCraft.Core.Announce;

/// <summary>
/// Reads published facts, coalesces them, works out what happens next with the scheduler's own evaluator, composes the
/// sentence and queues it when Announce is on (WI-140 R5.7, R6, TASK-053). It opens its own context, ignores the run
/// that just reported (so it never says "running"), reads runs as of the batch's commit, and never throws into the workflow (R5.10).
/// </summary>
public sealed class Announcer(
    IDbContextFactory<DevCraftDbContext> contexts,
    AnnouncementCoalescer coalescer,
    Func<AnnouncerSettings> settings,
    IUtteranceQueue queue,
    IServiceActivityLog? log = null)
{
    public static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(100);

    private readonly IServiceActivityLog _log = log ?? NullServiceActivityLog.Instance;

    /// <summary>Raised with each composed sentence, queued or not; tests read it.</summary>
    public event Action<string>? Composed;

    public void Accept(AnnouncementEvent item) => coalescer.Add(item);

    /// <summary>Composes and queues every batch whose window closed. Failures are logged; the next batch still runs.</summary>
    public void FlushDue()
    {
        IReadOnlyList<AnnouncementBatch> due;
        try
        {
            due = coalescer.Due();
        }
        catch (Exception exception)
        {
            Warn("The announcement batches could not be read", exception);
            return;
        }

        foreach (var batch in due)
        {
            try
            {
                var current = settings();
                if (!current.Enabled)
                {
                    continue;
                }

                var text = batch.IsBulk ? AnnouncementComposer.ComposeBulk(batch.BulkCount, batch.BulkOrigin) : Compose(batch, current);
                if (text.Length == 0)
                {
                    continue;
                }

                Composed?.Invoke(text);
                queue.Enqueue(new Utterance(text));
            }
            catch (Exception exception)
            {
                Warn($"An announcement for work item {batch.WorkItemId} could not be composed", exception);
            }
        }
    }

    /// <summary>Waits for facts and flushes due batches until stopped.</summary>
    public async Task RunAsync(System.Threading.Channels.ChannelReader<AnnouncementEvent> reader, CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var wait = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
                if (coalescer.PendingCount > 0)
                {
                    wait.CancelAfter(PollInterval);
                }

                try
                {
                    await reader.WaitToReadAsync(wait.Token);
                }
                catch (OperationCanceledException) when (!stoppingToken.IsCancellationRequested)
                {
                }

                while (reader.TryRead(out var item))
                {
                    Accept(item);
                }

                FlushDue();
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                Warn("The announcer loop failed and continues", exception);
            }
        }
    }

    private string Compose(AnnouncementBatch batch, AnnouncerSettings current)
    {
        using var db = contexts.CreateDbContext();
        var item = db.WorkItems.AsNoTracking().FirstOrDefault(w => w.Id == batch.WorkItemId);
        if (item is null)
        {
            return "";
        }

        var children = db.Features.AsNoTracking().Where(f => f.WorkItemId == item.Id).Select(f => f.Status).ToList();
        var ids = batch.Events.Where(e => e.FeatureId is not null).Select(e => e.FeatureId!.Value).Distinct().ToList();
        // As of the commit: the tick the report triggered may already have started the run being announced (PR #15 B1).
        var asOf = batch.Events.Min(e => e.CommittedAt);
        var features = new Dictionary<Guid, AnnouncementFeature>();
        foreach (var feature in db.Features.Include(f => f.WorkItem).Include(f => f.Repo).ThenInclude(r => r!.RepoGroup).Where(f => ids.Contains(f.Id)).ToList())
        {
            features[feature.Id] = new AnnouncementFeature(feature.Id, feature.Name,
                NextActionEvaluator.ForFeature(db, feature, current.ResolutionLimit, ignoreActiveRun: true, asOf));
        }

        var input = new AnnouncementInput(
            item.Number,
            item.Name,
            batch.Events,
            features,
            CapacityHint.SlotsFull(db, ids, current.MaxConcurrentAgents, asOf),
            new AnnouncementChildren(
                children.Count(s => s == FeatureStatus.Complete),
                children.Count(s => s == FeatureStatus.Canceled),
                children.Count(s => s is not (FeatureStatus.Complete or FeatureStatus.Canceled))),
            NameFeatures: children.Count > 1);
        return AnnouncementComposer.Compose(input);
    }

    private void Warn(string message, Exception exception) =>
        _log.Log(LogLevel.Warning, "Announce", "compose", $"{message}: {exception.Message}", exception);
}
