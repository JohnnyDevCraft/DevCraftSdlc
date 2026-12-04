namespace DevCraft.Core.Api.Contracts;

/// <summary>A Trello watcher as the service shows it, with its live run status.</summary>
public sealed record TrelloWatcherView(
    Guid Id,
    string BoardId,
    string BoardName,
    string IntakeListId,
    string IntakeListName,
    string ImportedListId,
    string ImportedListName,
    int IntervalSeconds,
    bool AutoReady,
    DateTime DateCreated,
    DateTime? LastRun,
    int LastImported,
    int TotalImported,
    string? LastError,
    int FailedCards);
