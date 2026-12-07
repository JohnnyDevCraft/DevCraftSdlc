using System.Text.Json;
using DevCraft.Core.Data;
using DevCraft.Core.Domain.ManagerSync;
using DevCraft.Core.ManagerSync.Api;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Core.ManagerSync.Directives;

/// <summary>
/// <see cref="IManagerDirectiveJournal"/> over the <c>ManagerDirectiveJournal</c> table (TASK-120). Each call uses its own
/// context, except <see cref="ApplyAsync"/>, which writes inside the operation's transaction.
/// </summary>
public sealed class ManagerDirectiveJournal(IDbContextFactory<DevCraftDbContext> factory, IClock clock) : IManagerDirectiveJournal
{
    private static readonly ManagerDirectiveState[] Unfinished =
    [
        ManagerDirectiveState.Received, ManagerDirectiveState.Acknowledged, ManagerDirectiveState.Started, ManagerDirectiveState.Applied,
    ];

    public async Task<ManagerDirectiveJournalEntry> ReceiveAsync(string origin, ManagerSyncDirective directive, CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        var id = Key(directive.Id);
        var existing = await db.ManagerDirectiveJournal.AsNoTracking()
            .SingleOrDefaultAsync(j => j.Origin == origin && j.DirectiveId == id, cancellationToken);
        if (existing is not null)
        {
            return existing;
        }

        var now = clock.UtcNow;
        var target = ManagerDirectiveTarget.Of(directive);
        var entry = new ManagerDirectiveJournalEntry
        {
            DirectiveId = id,
            Origin = origin,
            // A missing type is kept as "" so the entry is still journaled and rejected as an unknown type (review N1).
            Type = directive.Type is not { } type ? "" : type.Length > 64 ? type[..64] : type,
            TargetType = target?.JournalType,
            TargetId = target?.Id,
            Parameters = JsonSerializer.Serialize(directive, ManagerSyncJson.Options),
            State = ManagerDirectiveState.Received,
            ServerCreatedAt = directive.CreatedAt?.UtcDateTime,
            ServerExpiresAt = directive.ExpiresAt?.UtcDateTime,
            ReceivedAt = now,
            UpdatedAt = now,
        };
        db.ManagerDirectiveJournal.Add(entry);
        await db.SaveChangesAsync(cancellationToken);
        return entry;
    }

    public async Task<ManagerDirectiveJournalEntry?> FindAsync(string origin, Guid directiveId, CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        var id = Key(directiveId);
        return await db.ManagerDirectiveJournal.AsNoTracking().SingleOrDefaultAsync(j => j.Origin == origin && j.DirectiveId == id, cancellationToken);
    }

    public async Task<IReadOnlyList<ManagerDirectiveJournalEntry>> UnfinishedAsync(string origin, CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        var entries = await db.ManagerDirectiveJournal.AsNoTracking()
            .Where(j => j.Origin == origin && Unfinished.Contains(j.State))
            .ToListAsync(cancellationToken);
        return entries.OrderBy(j => j.ReceivedAt).ToList();
    }

    public Task MoveToAsync(Guid entryId, ManagerDirectiveState state, CancellationToken cancellationToken = default) =>
        UpdateAsync(entryId, (entry, now) =>
        {
            entry.State = state;
            switch (state)
            {
                case ManagerDirectiveState.Acknowledged:
                    entry.AcknowledgedAt = now;
                    break;
                case ManagerDirectiveState.Started:
                    entry.StartedAt = now;
                    break;
                case ManagerDirectiveState.Reported:
                    entry.ReportedAt = now;
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(state), state, "Use ApplyAsync, CloseAsync or EndAsync for this state.");
            }
        }, cancellationToken);

    public async Task ApplyAsync(DevCraftDbContext db, Guid entryId, ManagerDirectiveOutcome outcome, string? message, CancellationToken cancellationToken = default)
    {
        var entry = await db.ManagerDirectiveJournal.SingleAsync(j => j.Id == entryId, cancellationToken);
        Applied(entry, outcome, message, clock.UtcNow);
    }

    public Task CloseAsync(Guid entryId, ManagerDirectiveOutcome outcome, string message, CancellationToken cancellationToken = default) =>
        UpdateAsync(entryId, (entry, now) => Applied(entry, outcome, message, now), cancellationToken);

    public Task EndAsync(Guid entryId, string message, CancellationToken cancellationToken = default) =>
        UpdateAsync(entryId, (entry, now) =>
        {
            entry.State = ManagerDirectiveState.Reported;
            entry.Message = message;
            entry.ReportedAt = now;
        }, cancellationToken);

    public ManagerSyncDirective? ReadDirective(ManagerDirectiveJournalEntry entry)
    {
        if (string.IsNullOrWhiteSpace(entry.Parameters))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<ManagerSyncDirective>(entry.Parameters, ManagerSyncJson.Options);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Manager's ids are GUIDs; stored lowercase so a lookup never depends on how they were written.</summary>
    private static string Key(Guid directiveId) => directiveId.ToString("D");

    private static void Applied(ManagerDirectiveJournalEntry entry, ManagerDirectiveOutcome outcome, string? message, DateTime now)
    {
        entry.State = ManagerDirectiveState.Applied;
        entry.Outcome = outcome;
        entry.Message = message;
        entry.AppliedAt = now;
        entry.UpdatedAt = now;
    }

    private async Task UpdateAsync(Guid entryId, Action<ManagerDirectiveJournalEntry, DateTime> change, CancellationToken cancellationToken)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        var entry = await db.ManagerDirectiveJournal.SingleAsync(j => j.Id == entryId, cancellationToken);
        var now = clock.UtcNow;
        change(entry, now);
        entry.UpdatedAt = now;
        await db.SaveChangesAsync(cancellationToken);
    }
}
