using DevCraft.Core.Data;
using DevCraft.Core.Domain.ManagerSync;
using DevCraft.Core.ManagerSync.Api;

namespace DevCraft.Core.ManagerSync.Directives;

/// <summary>
/// The durable record of every remote directive handled here, keyed by origin and directive id (TASK-120, R30, R31, A7,
/// A8). Event ids are generated once when an entry is created, so every retry sends the same ids.
/// </summary>
public interface IManagerDirectiveJournal
{
    /// <summary>
    /// Returns the entry of <paramref name="directive"/> under <paramref name="origin"/>, inserting it as
    /// <see cref="ManagerDirectiveState.Received"/> (with the directive as received) only when the id is new.
    /// </summary>
    Task<ManagerDirectiveJournalEntry> ReceiveAsync(string origin, ManagerSyncDirective directive, CancellationToken cancellationToken = default);

    Task<ManagerDirectiveJournalEntry?> FindAsync(string origin, Guid directiveId, CancellationToken cancellationToken = default);

    /// <summary>Entries of <paramref name="origin"/> with work left: Received, Acknowledged, Started or Applied. Abandoned entries never appear.</summary>
    Task<IReadOnlyList<ManagerDirectiveJournalEntry>> UnfinishedAsync(string origin, CancellationToken cancellationToken = default);

    /// <summary>Records that the entry reached <paramref name="state"/> (Acknowledged, Started or Reported), with its time.</summary>
    Task MoveToAsync(Guid entryId, ManagerDirectiveState state, CancellationToken cancellationToken = default);

    /// <summary>
    /// Marks the entry <see cref="ManagerDirectiveState.Applied"/> with its outcome on <paramref name="db"/>, inside the
    /// caller's transaction, so the effect and the entry commit together (R30). The caller saves.
    /// </summary>
    Task ApplyAsync(DevCraftDbContext db, Guid entryId, ManagerDirectiveOutcome outcome, string? message, CancellationToken cancellationToken = default);

    /// <summary>Marks the entry <see cref="ManagerDirectiveState.Applied"/> with an outcome that changed nothing (a rejection or failure).</summary>
    Task CloseAsync(Guid entryId, ManagerDirectiveOutcome outcome, string message, CancellationToken cancellationToken = default);

    /// <summary>Ends an entry Manager will not let run (acknowledge answered Expired or a final status): nothing is reported.</summary>
    Task EndAsync(Guid entryId, string message, CancellationToken cancellationToken = default);

    /// <summary>The directive as it was received, or null when the stored copy cannot be read.</summary>
    ManagerSyncDirective? ReadDirective(ManagerDirectiveJournalEntry entry);
}
