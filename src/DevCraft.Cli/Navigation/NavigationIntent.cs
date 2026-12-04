namespace DevCraft.Cli.Navigation;

/// <summary>What the operator asked for in a navigable list (Beta 12 TASK-010).</summary>
public enum NavigationIntent
{
    /// <summary>Space or Enter on a row: open its menu.</summary>
    Open,

    /// <summary>Esc: leave the list.</summary>
    Back,

    /// <summary><c>r</c> or F5.</summary>
    Refresh,

    /// <summary><c>t</c>: the list's toggle, for example Complete and Canceled on the board.</summary>
    Toggle,

    /// <summary><c>/</c>: search or filter.</summary>
    Filter,

    /// <summary><c>n</c>: create a new item.</summary>
    New,
}
