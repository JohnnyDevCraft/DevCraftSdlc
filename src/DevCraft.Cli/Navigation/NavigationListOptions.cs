namespace DevCraft.Cli.Navigation;

/// <summary>
/// A navigable list: a title, the rows, optional notes shown above them (for example loop errors), and the key hints.
/// </summary>
public sealed record NavigationListOptions(
    string Title,
    IReadOnlyList<NavigationItem> Items,
    IReadOnlyList<string>? Notes = null,
    string Hints = NavigationListOptions.DefaultHints)
{
    public const string DefaultHints = "Arrows move, Space or Enter opens, r refreshes, / filters, n new, Esc back";
}
