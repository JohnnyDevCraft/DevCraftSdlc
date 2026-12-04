namespace DevCraft.Cli.Navigation;

/// <summary>The intent and, for Open, the id of the row.</summary>
public sealed record NavigationResult(NavigationIntent Intent, string? ItemId);
