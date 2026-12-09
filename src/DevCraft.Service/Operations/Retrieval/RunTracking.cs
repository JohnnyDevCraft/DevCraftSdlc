using DevCraft.Core;
using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using DevCraft.Core.Retrieval;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Service.Operations.Retrieval;

/// <summary>
/// Records what a run read (WI-132 R4.5, TASK-160, TASK-161): a manifest request with the run ID marks the run as
/// validated at completion, and serving the last chunk of a resource or log records a full retrieval of that revision.
/// Every run ID is checked first; a foreign or closed run is refused and nothing is recorded (A9).
/// </summary>
public static class RunTracking
{
    /// <summary>Read-only, so no test can change the time other parallel tests see.</summary>
    public static IClock Clock { get; } = SystemClock.Instance;

    public sealed record Validation(AgentRun? Run, IResult? Refusal);

    /// <summary>The Feature's resource set for a request, or why it is refused (unknown Feature, foreign or closed run).</summary>
    public sealed record Loaded(FeatureResourceSet? Set, IResult? Refusal);

    /// <param name="requiredLogs">False for a single resource read: it skips the required log selection and loads no log body (R2.10).</param>
    public static async Task<Loaded> LoadAsync(DevCraftDbContext db, Guid featureId, Guid? runId, CancellationToken cancellationToken, bool requiredLogs = true)
    {
        if (!await db.Features.AnyAsync(f => f.Id == featureId, cancellationToken))
        {
            return new Loaded(null, RetrievalResults.NotFound("Feature not found."));
        }

        var run = await ValidateAsync(db, featureId, runId, cancellationToken);
        return run.Refusal is not null
            ? new Loaded(null, run.Refusal)
            : new Loaded(FeatureResourceSet.Load(db, featureId, run.Run, requiredLogs), null);
    }

    public static async Task<Validation> ValidateAsync(DevCraftDbContext db, Guid featureId, Guid? runId, CancellationToken cancellationToken)
    {
        if (runId is not { } id)
        {
            return new Validation(null, null);
        }

        var run = await db.AgentRuns.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, cancellationToken);
        if (run is null || run.FeatureId != featureId)
        {
            return new Validation(null, RetrievalResults.NotFound("No such run on this Feature."));
        }

        return FeatureResourceSet.RunIsOpen(run)
            ? new Validation(run, null)
            : new Validation(null, RetrievalResults.Conflict("run_closed", "This run has ended or already reported; nothing was recorded for it."));
    }

    public static async Task ManifestRequestedAsync(DevCraftDbContext db, AgentRun? run, CancellationToken cancellationToken)
    {
        if (run is null || run.ManifestRequestedAt is not null)
        {
            return;
        }

        var now = Clock.UtcNow;
        await db.AgentRuns.Where(r => r.Id == run.Id && r.ManifestRequestedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.ManifestRequestedAt, now), cancellationToken);
    }

    /// <summary>Records a full retrieval when <paramref name="chunk"/> is the last one of its revision.</summary>
    public static async Task RetrievedAsync(DevCraftDbContext db, AgentRun? run, ResourceChunk chunk, CancellationToken cancellationToken)
    {
        if (run is null || !chunk.Complete)
        {
            return;
        }

        var existing = await db.RunResources.FirstOrDefaultAsync(
            r => r.RunId == run.Id && r.ResourceId == chunk.Id && r.Revision == chunk.Revision, cancellationToken);
        if (existing is null)
        {
            db.RunResources.Add(new RunResource { RunId = run.Id, ResourceId = chunk.Id, Revision = chunk.Revision, RetrievedAt = Clock.UtcNow });
        }
        else
        {
            existing.RetrievedAt ??= Clock.UtcNow;
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // Another request recorded the same retrieval first; the unique index keeps one row.
        }
    }
}
