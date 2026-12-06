using DevCraft.Core.Data;
using DevCraft.Core.Domain.ManagerSync;
using DevCraft.Core.ManagerSync.Api;
using DevCraft.Core.ManagerSync.Directives;

namespace DevCraft.Service.Tests.ManagerSync.Directives;

/// <summary>
/// The real journal, except that the Applied write made inside the operation's transaction throws once, as if the process
/// died just before the commit (an <see cref="OperationCanceledException"/>, which the executor never swallows).
/// </summary>
public sealed class CrashingDirectiveJournal(IManagerDirectiveJournal inner) : IManagerDirectiveJournal
{
    public bool CrashOnApply { get; set; } = true;

    public Task<ManagerDirectiveJournalEntry> ReceiveAsync(string origin, ManagerSyncDirective directive, CancellationToken cancellationToken = default) =>
        inner.ReceiveAsync(origin, directive, cancellationToken);

    public Task<ManagerDirectiveJournalEntry?> FindAsync(string origin, Guid directiveId, CancellationToken cancellationToken = default) =>
        inner.FindAsync(origin, directiveId, cancellationToken);

    public Task<IReadOnlyList<ManagerDirectiveJournalEntry>> UnfinishedAsync(string origin, CancellationToken cancellationToken = default) =>
        inner.UnfinishedAsync(origin, cancellationToken);

    public Task MoveToAsync(Guid entryId, ManagerDirectiveState state, CancellationToken cancellationToken = default) =>
        inner.MoveToAsync(entryId, state, cancellationToken);

    public async Task ApplyAsync(DevCraftDbContext db, Guid entryId, ManagerDirectiveOutcome outcome, string? message, CancellationToken cancellationToken = default)
    {
        await inner.ApplyAsync(db, entryId, outcome, message, cancellationToken);
        if (CrashOnApply)
        {
            CrashOnApply = false;
            throw new OperationCanceledException("Simulated crash before commit.");
        }
    }

    public Task CloseAsync(Guid entryId, ManagerDirectiveOutcome outcome, string message, CancellationToken cancellationToken = default) =>
        inner.CloseAsync(entryId, outcome, message, cancellationToken);

    public Task EndAsync(Guid entryId, string message, CancellationToken cancellationToken = default) =>
        inner.EndAsync(entryId, message, cancellationToken);

    public ManagerSyncDirective? ReadDirective(ManagerDirectiveJournalEntry entry) => inner.ReadDirective(entry);
}
