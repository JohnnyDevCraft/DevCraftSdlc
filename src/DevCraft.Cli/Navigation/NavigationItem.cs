namespace DevCraft.Cli.Navigation;

/// <summary>A row of a navigable list. Rows are told apart by id, never by label, because names repeat.</summary>
public sealed record NavigationItem(string Id, string Label);
