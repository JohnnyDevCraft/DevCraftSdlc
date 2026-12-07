namespace DevCraft.Core.FeatureReads;

/// <summary>A log index page; follow <see cref="NextCursor"/> while <see cref="HasMore"/> is true.</summary>
public sealed record LogIndexPage(IReadOnlyList<LogIndexItem> Items, bool HasMore, string? NextCursor, BudgetInfo Budget);
