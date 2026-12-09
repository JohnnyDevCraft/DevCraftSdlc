namespace DevCraft.Core.Api.Contracts;

/// <summary>
/// One page of the Feature log index (WI-132 R2.1-R2.4). <see cref="Total"/> counts the matching entries in the
/// snapshot the first page fixed; <see cref="Next"/> continues that snapshot and is null on the last page.
/// </summary>
public sealed record LogIndexPage(
    Guid FeatureId,
    string Order,
    int Total,
    int Returned,
    int Remaining,
    string? Next,
    IReadOnlyList<LogIndexItem> Items);
