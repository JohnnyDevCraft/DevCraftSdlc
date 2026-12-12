namespace DevCraft.Core.Automation;

/// <summary>The id of a command DevCraft started, or why it did not.</summary>
public sealed record ValidationCommandStart(Guid? Id, string? Error);
