namespace DevCraft.Core.Migration;

/// <summary>
/// A Version 1 log entry or summary in a storage-neutral shape, read from the flat files or from MongoDB. <c>Type</c> is
/// the summary type, or the entry's context type when the source has one.
/// </summary>
public sealed record V1SituationRow(string? RowId, DateTime? Date, string Text, string? Type, bool Compressed);
