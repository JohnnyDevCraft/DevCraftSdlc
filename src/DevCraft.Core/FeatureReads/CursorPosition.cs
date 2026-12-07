namespace DevCraft.Core.FeatureReads;

/// <summary>A position in log order, <c>(LogDate, Id)</c>; a null date sorts as the oldest.</summary>
public sealed record CursorPosition(DateTime? Date, Guid Id);
