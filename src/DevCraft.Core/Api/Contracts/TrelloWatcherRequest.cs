namespace DevCraft.Core.Api.Contracts;

public sealed record TrelloWatcherRequest(string? BoardId, string? IntakeListId, string? ImportedListId, int IntervalSeconds, bool AutoReady);
